using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Scenario.Editor
{
    public static class ScenarioRuntimeSmokeTest
    {
        [MenuItem("LovePlus/Verify ScenarioRuntime v1")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "ScenarioRuntime v1 smoke test passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_V1_OK");
        }

        public static void RunNativeScriptCallFromCommandLine()
        {
            TestNestedToken64CallAndReturn();
            TestNestedToken64CallAndReturn(nativeCall: true);
            TestNestedToken64CallAndReturn(dialogueCall: true);
            Debug.Log("LOVEPLUS_NATIVE_SCRIPT_CALL_OK");
        }

        public static void RunExternalFailureFromCommandLine()
        {
            for (var caseIndex = 0; caseIndex < 16; caseIndex++)
            {
                var mode = caseIndex % 8;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var original = new InvalidOperationException("first presentation failure");
                var secondary = new ObjectDisposedException("retired scene");
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue);
                var writes = 0;
                var faults = 0;
                ScenarioRuntime runtime = null;
                var selectedMode = mode;
                Func<ScenarioCommandResult> invoke = () =>
                {
                    if (selectedMode >= 1 && selectedMode <= 3 || selectedMode == 7)
                        runtime.ReportExternalFailure(original);
                    if (selectedMode == 3) throw secondary;
                    return selectedMode == 1 ? ScenarioCommandResult.Completed(99) : ScenarioCommandResult.Suspended(ticket);
                };
                commands.Register(65500, _ => invoke());
                commands.Register(65501, _ => { writes++; return ScenarioCommandResult.Completed(); });
                runtime = new ScenarioRuntime(new ScenarioGameState(), commands, new ExternalFailureDispatch(invoke));
                runtime.Debugger.PauseOnError = caseIndex >= 8;
                runtime.ExecutionFaulted += error => { faults++; Require(ReferenceEquals(error, original), "External failure lost its first exception."); };
                if (mode == 0) runtime.NativeCommandStarted += _ => runtime.ReportExternalFailure(original);
                if (mode == 4) runtime.NativeCommandExecuted += (_, __) => runtime.ReportExternalFailure(original);
                if (mode == 6) runtime.ExecutionResumed += (_, __) => runtime.ReportExternalFailure(original);
                var first = NativeCall(65500, "external_failure_wait");
                if (mode == 7) first.op = "dispatch_id";
                var status = runtime.Start(new ScenarioObjectIr
                {
                    index = 0,
                    entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "L_0000", operations = new[] { first, NativeCall(65501, "must_not_write") },
                        state_out = StateOut(Constant(0)), terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    } }
                });
                if (mode == 5 || mode == 6)
                {
                    Require(status == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, ticket), "External failure fixture did not suspend.");
                    if (mode == 5) runtime.ReportExternalFailure(original);
                    else runtime.Resume(ticket);
                }
                runtime.ReportExternalFailure(secondary);
                Require(runtime.Status == ScenarioRuntimeStatus.Faulted && runtime.PendingTicket == null &&
                    ReferenceEquals(runtime.Error, original) && faults == 1 && writes == 0 &&
                    runtime.Run() == ScenarioRuntimeStatus.Faulted, "External failure resumed or wrote after rollback.");
                var rejected = false;
                try { runtime.Resume(ticket); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "A retired ticket resumed a faulted VM.");
            }
            var debugCommands = LovePlusNativeCommands.CreateDefault(null);
            var debugError = new InvalidOperationException("ordinary debugger control");
            debugCommands.Register(65500, _ => throw debugError);
            var debugRuntime = new ScenarioRuntime(new ScenarioGameState(), debugCommands);
            debugRuntime.Debugger.PauseOnError = true;
            debugRuntime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { NativeCall(65500, "ordinary_debugger_failure") },
                    state_out = StateOut(Constant(0)), terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                } }
            });
            Require(debugRuntime.Status == ScenarioRuntimeStatus.DebugPaused && ReferenceEquals(debugRuntime.Error, debugError) &&
                debugRuntime.ResumeDebug() == ScenarioRuntimeStatus.Faulted, "Ordinary debugger error breakpoints stopped working.");
            debugRuntime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { NativeCall(65500, "external_failure_during_debug_pause") },
                    state_out = StateOut(Constant(0)), terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                } }
            });
            Require(debugRuntime.Status == ScenarioRuntimeStatus.DebugPaused, "Debugger-pause fault fixture did not pause.");
            debugRuntime.ReportExternalFailure(new ObjectDisposedException("late debug owner"));
            Require(debugRuntime.Status == ScenarioRuntimeStatus.Faulted && ReferenceEquals(debugRuntime.Error, debugError) &&
                debugRuntime.CurrentDebugPause == null && debugRuntime.PendingTicket == null,
                "External failure retained a debug pause or replaced its first exception.");
            Debug.Log("LOVEPLUS_EXTERNAL_FAILURE_OK:18 synchronous, suspended, dispatch, debugger and late-resume boundaries");
        }

        private sealed class ExternalFailureDispatch : IScenarioDispatchHandler
        {
            private readonly Func<ScenarioCommandResult> invoke;
            public ExternalFailureDispatch(Func<ScenarioCommandResult> invoke) { this.invoke = invoke; }
            public ScenarioCommandResult Execute(ScenarioRuntime runtime, ScenarioOperation operation) => invoke();
        }

        public static void RunFashionFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            TestFashionSelectorLayoutAndCommands(repository);
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_FASHION_OK");
        }

        public static void RunPresentationFixesFromCommandLine()
        {
            TestMotionPlaybackQueue();
            Debug.Log("LOVEPLUS_SCENARIO_PRESENTATION_FIXES_OK");
        }

        public static void RunCameraFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            TestCameraSelectorLayoutAndCommands(repository);
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_CAMERA_OK");
        }

        public static void RunBackgroundFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            TestBackgroundSelectorLayoutAndCommands(repository);
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_BACKGROUND_OK");
        }

        public static void RunAllPresentationBarrierFromCommandLine()
        {
            TestAllPresentationBarrier();
            Debug.Log("LOVEPLUS_SCENARIO_ALL_PRESENTATION_BARRIER_OK");
        }

        public static void RunFadeFromCommandLine()
        {
            TestScreenCommands();
            TestDialogueVisibilityBoundary();
            TestPortableScreenBoundaryReset();
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_FADE_OK");
        }

        public static void RunProgressionFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            TestProgressionEventAndSave(repository);
            Debug.Log("LOVEPLUS_SCENARIO_RUNTIME_PROGRESSION_OK");
        }

        private static void RunAll()
        {
            RunExternalFailureFromCommandLine();
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            TestSceneDataRandomAccessAndBindings(repository);
            TestRepresentativeScenario(repository);
            TestExpressionSlotsDispatchAndBackground();
            TestDivideByZeroMatchesOriginalVm();
            TestRepeatedSlotSnapshotRefresh();
            TestNestedToken64CallAndReturn();
            TestNestedToken64CallAndReturn(nativeCall: true);
            TestNestedToken64CallAndReturn(dialogueCall: true);
            TestOpeningScenarioClosure(repository);
            TestScriptP000ResourceSelectors(repository);
            TestOpeningScenarioChoicesAndState(repository);
            TestProgressionEventAndSave(repository);
            TestCoherentDemoFlow();
            TestDialogueTextResolver();
            TestMotionPlaybackQueue();
            TestAllPresentationBarrier();
            TestPresentationSelectorLayout(repository);
            TestOpeningMotionPackContract(repository);
            TestCameraSelectorLayoutAndCommands(repository);
            TestBackgroundSelectorLayoutAndCommands(repository);
            TestFashionSelectorLayoutAndCommands(repository);
            TestAudioSelectorLayoutAndCommands(repository);
            TestRandomAudioRuntimeContract(repository);
            TestRandomBcseqInterpreter(repository);
            TestRandomSoundFontPcm(repository);
            TestTouchCommands();
            TestScreenCommands();
            TestDialogueVisibilityBoundary();
            TestPortableScreenBoundaryReset();
            TestMobileSafeArea();
            TestDialogueTextScrolling();
            TestSceneDataDispatchFixtures(repository);
            TestCompatibilityFallbackPolicy();
            TestGeneratedCompatibilityPolicy(repository);
        }

        private static void TestMotionPlaybackQueue()
        {
            var queue = new LovePlusMotionPlaybackQueue();
            var first = queue.Request(
                10u,
                new uint[] { 1000u, 0u, 10u },
                queued: false);
            Require(first != null && first.Selector == 10u &&
                    first.Arguments.SequenceEqual(
                        new uint[] { 1000u, 0u, 10u }) &&
                    queue.HasCurrent && !queue.HasQueued &&
                    !queue.IsComplete,
                "direct motion did not become the active visible motion");

            var deferred = queue.Request(
                20u,
                new uint[] { 500u, 1000u, 20u },
                queued: true);
            Require(deferred == null && queue.CurrentSelector == 10u &&
                    queue.HasQueued && queue.QueuedSelector == 20u,
                "nextMotion replaced the active visible motion instead of queuing");

            var next = queue.CompleteCurrent();
            Require(next != null && next.Selector == 20u &&
                    next.Arguments.SequenceEqual(
                        new uint[] { 500u, 1000u, 20u }) &&
                    queue.CurrentSelector == 20u && !queue.HasQueued,
                "queued motion did not become active after the prior motion completed");
            Require(queue.CompleteCurrent() == null && queue.IsComplete,
                "motion completion remained suspended after the visible queue drained");

            Require(queue.Request(30u, new uint[] { 30u }, queued: true) == null &&
                    !queue.HasCurrent && queue.QueuedSelector == 30u,
                "nextMotion promoted a successor before there was a current motion");
            queue.Request(40u, new uint[] { 40u }, queued: true);
            Require(queue.CompleteCurrent() == null && !queue.HasCurrent &&
                    queue.PendingCount == 1 && queue.QueuedSelector == 40u,
                "A second idle nextMotion must replace the slot, which stays queued without a current motion");
            var replacement = queue.Request(
                50u,
                new uint[] { 50u },
                queued: false);
            Require(replacement != null && replacement.Selector == 50u &&
                    !queue.HasQueued,
                "direct motion did not replace and clear the pending queue");
        }

        private static void TestAllPresentationBarrier()
        {
            var screenBusy = true;
            var cameraBusy = true;
            var backgroundBusy = false;
            var barrier = new ScenarioAllPresentationBarrier(
                () => screenBusy,
                () => cameraBusy,
                () => backgroundBusy);

            var ticket = barrier.CreateWaitTicket();
            Require(
                ticket != null &&
                ticket.Kind == ScenarioTicketKind.AllPresentation &&
                !barrier.IsComplete(ticket),
                "cmdAllWait did not suspend while screen/camera presentation was active.");

            screenBusy = false;
            Require(
                !barrier.IsComplete(ticket),
                "cmdAllWait completed before every captured presentation source was idle.");

            cameraBusy = false;
            backgroundBusy = true;
            Require(
                !barrier.IsComplete(ticket),
                "cmdAllWait ignored presentation work that became active behind the barrier.");

            backgroundBusy = false;
            Require(
                barrier.IsComplete(ticket) &&
                !barrier.IsComplete(ticket) &&
                barrier.CreateWaitTicket() == null,
                "cmdAllWait ticket did not complete exactly once after all presentation became idle.");

            screenBusy = true;
            var commands = LovePlusNativeCommands.CreateDefault(
                null,
                createAllWaitTicket: barrier.CreateWaitTicket);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[] { NativeCall(1, "cmdAllWait") },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = Constant(0)
                        }
                    }
                }
            }, 0);
            Require(
                status == ScenarioRuntimeStatus.Suspended &&
                runtime.PendingTicket.Kind == ScenarioTicketKind.AllPresentation,
                "native command 1 did not expose the all-presentation barrier to the VM.");
            screenBusy = false;
            Require(
                barrier.IsComplete(runtime.PendingTicket) &&
                runtime.Resume(runtime.PendingTicket) == ScenarioRuntimeStatus.Completed,
                "cmdAllWait did not resume the VM after presentation completion.");

            var realtimeSeconds = 0.0;
            var criticalBusy = false;
            var appearanceBusy = true;
            var budgetedBarrier = new ScenarioAllPresentationBarrier(
                new Func<bool>[] { () => criticalBusy },
                new Func<bool>[] { () => appearanceBusy },
                0.25,
                () => realtimeSeconds);
            var budgetedTicket = budgetedBarrier.CreateWaitTicket();
            realtimeSeconds = 0.249;
            Require(
                !budgetedBarrier.IsComplete(budgetedTicket),
                "cmdAllWait skipped the bounded appearance grace period.");
            realtimeSeconds = 0.25;
            Require(
                budgetedBarrier.IsComplete(budgetedTicket),
                "slow portable appearance loading extended a covered transition beyond its budget.");

            criticalBusy = true;
            var criticalTicket = budgetedBarrier.CreateWaitTicket();
            realtimeSeconds = 10.0;
            Require(
                !budgetedBarrier.IsComplete(criticalTicket),
                "a wait budget incorrectly bypassed a critical presentation transition.");
            criticalBusy = false;
            Require(
                budgetedBarrier.IsComplete(criticalTicket),
                "a completed critical transition did not release cmdAllWait.");
        }

        private static void TestCoherentDemoFlow()
        {
            var flow = LovePlusDemoStoryFlow.Default;
            var storyKeys = flow.Scenes.Where(scene => scene.IncludedInStoryRoute)
                .Select(scene => scene.Key).ToArray();
            Require(flow.Scenes.Count == 14 &&
                    storyKeys.SequenceEqual(new[]
                    {
                        "p000", "t000", "t001-o00", "t001-o01", "t001-o04",
                        "t001-o05", "t001-o12"
                    }) &&
                    flow.RequireScene("p000").SceneId == "lp2:script:p000" &&
                    flow.RequireScene("t000").IncludedInStoryRoute &&
                    flow.RequireScene("t000").RequiredStoryCharacter == 0 &&
                    flow.RequireScene("t001-o04").PresentsChoice &&
                    flow.RequireScene("t001-o04").ObjectIndex == 4 &&
                    flow.RequireScene("t001-o04").ScenarioIrFile ==
                        "NLP_01_t001_object4.scenario.json" &&
                    flow.RequireScene("p050-o00").ObjectIndex == 0 &&
                    flow.RequireScene("p050-o00").RequiredStoryCharacter == 0 &&
                    !flow.RequireScene("p050-o00").VisibleInSceneSelect &&
                    flow.RequireScene("p050-o01").ObjectIndex == 1 &&
                    flow.RequireScene("p050-o01").RequiredStoryCharacter == 1 &&
                    !flow.RequireScene("p050-o01").VisibleInSceneSelect &&
                    flow.RequireScene("p050-o02").ObjectIndex == 2 &&
                    flow.RequireScene("p050-o02").RequiredStoryCharacter == 2 &&
                    !flow.RequireScene("p050-o02").VisibleInSceneSelect &&
                    !flow.RequireScene("t028").IncludedInStoryRoute &&
                    flow.RequireScene("t028").Dependencies.Any(dependency =>
                        dependency.SceneId == "lp2:script:t800") &&
                    flow.RequireScene("t000").Dependencies.Any(dependency =>
                        dependency.SceneId == "lp2:script:p800") &&
                    LovePlusOriginalCalendarDateSeed.SeasonIndexForMonth(3) == 0 &&
                    LovePlusOriginalCalendarDateSeed.SeasonIndexForMonth(6) == 1 &&
                    LovePlusOriginalCalendarDateSeed.SeasonIndexForMonth(9) == 2 &&
                    LovePlusOriginalCalendarDateSeed.SeasonIndexForMonth(12) == 3 &&
                    LovePlusDemoStoryFlow.OpeningBackgroundContextMask(0) == 0x11 &&
                    LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1) == 0x12 &&
                    LovePlusDemoStoryFlow.OpeningBackgroundContextMask(2) == 0x14 &&
                    LovePlusDemoStoryFlow.OpeningBackgroundContextMask(3) == 0x18 &&
                    flow.SceneSelectScenes.Count == 5 &&
                    flow.SceneSelectScenes[0].Key == "p000" &&
                    flow.SceneSelectScenes[1].Key == "t000" &&
                    flow.SceneSelectScenes[2].Key == "k000" &&
                    flow.SceneSelectScenes[3].Key == "a000" &&
                    flow.SceneSelectScenes[4].Key == "t028" &&
                    flow.RequireScene("t000").OpeningCharacter == 0 &&
                    flow.RequireScene("k000").OpeningCharacter == 1 &&
                    flow.RequireScene("a000").OpeningCharacter == 2 &&
                    flow.RequireScene("t000").UsesOpeningSeasonObject &&
                    flow.RequireScene("k000").UsesOpeningSeasonObject &&
                    flow.RequireScene("a000").UsesOpeningSeasonObject,
                "demo catalog must expose the frozen Manaka route and all replay branches.");

            var directory = Path.Combine(
                Path.GetTempPath(), "loveplus-demo-flow-" + Guid.NewGuid().ToString("N"));
            try
            {
                var session = new LovePlusPersistentSession(
                    new LovePlusJsonSaveStore(directory));
                Require(flow.FindNextStoryScene(session.Progression)?.Key == "p000",
                    "new demo progression did not start at p000.");
                session.BeginEvent(flow.RequireScene("t000").StoryEventId);
                session.CompleteEvent(recordCompletion: false);
                Require(
                    !session.Progression.HasCompletedEvent(
                        flow.RequireScene("t000").StoryEventId) &&
                    flow.FindNextStoryScene(session.Progression)?.Key == "p000" &&
                    session.Progression.Calendar.Day == 0 &&
                    session.Progression.Calendar.DayPart == 0 &&
                    session.Progression.OpeningProfile.Character == -1,
                    "isolated heroine replay changed the saved story route or opening profile.");
                session.BeginEvent(flow.Scenes[0].StoryEventId);
                session.Progression.OpeningProfile.SetCharacter(0);
                session.CompleteEvent(recordCompletion: true);
                Require(flow.FindNextStoryScene(session.Progression)?.Key == "t000",
                    "Manaka opening did not continue to the character introduction.");
                foreach (var key in storyKeys.Skip(1))
                {
                    Require(flow.FindNextStoryScene(session.Progression)?.Key == key,
                        "Frozen route order diverged before " + key);
                    session.BeginEvent(flow.RequireScene(key).StoryEventId);
                    session.CompleteEvent(recordCompletion: true);
                }
                Require(flow.FindNextStoryScene(session.Progression) == null &&
                        flow.RequireScene("t028").Key == "t028" &&
                        flow.RequireScene("t117").Key == "t117",
                    "completed route or direct regression-scene lookup is inconsistent.");

                foreach (var character in new[] { 1, 2 })
                {
                    var alternateSession = new LovePlusPersistentSession(
                        new LovePlusJsonSaveStore(Path.Combine(directory, $"girl-{character}")));
                    alternateSession.BeginEvent(flow.RequireScene("p000").StoryEventId);
                    alternateSession.Progression.OpeningProfile.SetCharacter(character);
                    alternateSession.CompleteEvent(recordCompletion: true);
                    Require(flow.FindNextStoryScene(alternateSession.Progression) == null,
                        $"heroine {character} incorrectly continued into the Manaka-only route.");
                }
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        private static void TestCameraSelectorLayoutAndCommands(string repository)
        {
            Require(
                Mathf.Approximately(
                    LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                        20f, 400f / 240f),
                    24.85951f) &&
                Mathf.Abs(
                    LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                        20f, 1216f / 2688f) - 40.14607f) < 0.001f &&
                Mathf.Approximately(
                    LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                        20f,
                        LovePlusCameraPresentationController.OriginalCharacterScreenAspect),
                    24.85951f) &&
                Mathf.Approximately(
                    LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                        20f, 1f),
                    24.85951f) &&
                Mathf.Approximately(
                    LovePlusCameraPresentationController.PortableCharacterFramingScale,
                    0.8f),
                "Portrait dialogue must use the requested 0.8 character framing scale.");
            Require(
                !LovePlusCameraPresentationController
                    .CharacterPresentationReadyForCameraMove(
                        sessionActive: true,
                        characterVisible: true,
                        appearanceLoading: true,
                        hasVisiblePublishedAppearance: false) &&
                !LovePlusCameraPresentationController
                    .CharacterPresentationReadyForCameraMove(
                        sessionActive: true,
                        characterVisible: true,
                        appearanceLoading: false,
                        hasVisiblePublishedAppearance: false) &&
                LovePlusCameraPresentationController
                    .CharacterPresentationReadyForCameraMove(
                        sessionActive: true,
                        characterVisible: true,
                        appearanceLoading: false,
                        hasVisiblePublishedAppearance: true) &&
                LovePlusCameraPresentationController
                    .CharacterPresentationReadyForCameraMove(
                        sessionActive: false,
                        characterVisible: true,
                        appearanceLoading: false,
                        hasVisiblePublishedAppearance: false) &&
                LovePlusCameraPresentationController
                    .CharacterPresentationReadyForCameraMove(
                        sessionActive: true,
                        characterVisible: false,
                        appearanceLoading: true,
                        hasVisiblePublishedAppearance: false),
                "camMoveType must not advance a visible external character before its " +
                "first published frame is ready.");
            var path = Path.Combine(
                repository, "resource", "animations", "runtime",
                "unity_camera_presets_v1.json");
            var document = LovePlusCameraPresetDocument.FromJson(File.ReadAllText(path));
            Require(document.entries.Length == 1014, "camera preset count changed unexpectedly.");
            Require(document.TryGet(10, 0, out var selector10),
                "Manaka selector 10 camera did not resolve.");
            Require(selector10.asset == "cam_tkn_suwari_mid_0.cdb" &&
                    selector10.position_original_cm.SequenceEqual(new[] { 0f, 138f, 180f }) &&
                    selector10.look_at_original_cm.SequenceEqual(new[] { 0f, 128f, 30f }) &&
                    selector10.field_of_view_degrees == 20f,
                "Manaka selector 10 camera values changed unexpectedly.");
            Require(
                document.TryGet(19, 0, out var selector19) &&
                document.TryGet(0, 0, out var selector0) &&
                selector19.position_original_cm.SequenceEqual(
                    new[] { 0f, 45f, 150f }) &&
                selector19.look_at_original_cm.SequenceEqual(
                    new[] { 0f, 25f, 0f }) &&
                selector0.position_original_cm.SequenceEqual(
                    new[] { 0f, 145f, 150f }) &&
                selector0.look_at_original_cm.SequenceEqual(
                    new[] { 0f, 125f, 0f }) &&
                selector19.field_of_view_degrees == 20f &&
                selector0.field_of_view_degrees == 20f,
                "t000 object3 must pan upward 100 cm from camera selector 19 to 0.");
            Require(document.TryGet(5, 0, out var selector5) &&
                    selector5.orientation_angle_a_degrees == 202.5f &&
                    LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                        selector5.orientation_angle_a_degrees) == 36864 &&
                    Mathf.Approximately(
                        LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(36864),
                        202.5f),
                "camera fixed-angle conversion no longer matches the original 16-bit turn.");
            Require(document.TryGet(400, 0, out var fallback) && fallback.selector == 0,
                "missing Manaka camera selector did not use selector-zero fallback.");
            var cameraObject = new GameObject("Original Camera Logic Test", typeof(Camera));
            var coordinateObject = new GameObject("Original Camera Coordinate Test");
            try
            {
                var camera = cameraObject.GetComponent<Camera>();
                var controller = cameraObject.AddComponent<LovePlusCameraPresentationController>();
                controller.Initialize(camera, coordinateObject.transform, document, 0);

                controller.SetCamera(5);
                var yawUnits =
                    LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                        selector5.orientation_angle_a_degrees);
                var expectedYaw = Quaternion.AngleAxis(
                    -LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(yawUnits),
                    Vector3.up);
                var nativePosition = expectedYaw * new Vector3(0f, 1.45f, 1.5f);
                var expectedPosition = new Vector3(
                    -nativePosition.x, nativePosition.y, nativePosition.z);
                Require(
                    Vector3.Distance(camera.transform.position, expectedPosition) < 0.0001f,
                    "camSetType did not apply native fixed yaw before the glTF X reflection.");

                Require(document.TryGet(432, 0, out var rolledPreset),
                    "fixed-roll camera selector 432 did not resolve.");
                controller.SetCamera(432);
                var rolledPosition = new Vector3(
                    -rolledPreset.position_original_cm[0],
                    rolledPreset.position_original_cm[1],
                    rolledPreset.position_original_cm[2]) / 100f;
                var rolledLookAt = new Vector3(
                    -rolledPreset.look_at_original_cm[0],
                    rolledPreset.look_at_original_cm[1],
                    rolledPreset.look_at_original_cm[2]) / 100f;
                var rollUnits =
                    LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                        rolledPreset.orientation_angle_b_degrees);
                var expectedRotation = Quaternion.LookRotation(
                    rolledLookAt - rolledPosition,
                    Vector3.up) *
                    Quaternion.AngleAxis(
                        -LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(
                            rollUnits),
                        Vector3.forward);
                Require(
                    Quaternion.Angle(camera.transform.rotation, expectedRotation) < 0.001f,
                    "camSetType did not apply the original fixed roll after its look-at matrix.");

                camera.transform.position += Vector3.one;
                var externallyAdjustedPosition = camera.transform.position;
                controller.SetCamera(432);
                Require(camera.transform.position == externallyAdjustedPosition,
                    "repeating the current camera selector must be an original no-op.");

                controller.SetCamera(0);
                var manakaHeight = camera.transform.position.y;
                controller.CharacterAxis = 1;
                controller.SetCamera(0);
                Require(camera.transform.position.y > manakaHeight,
                    "changing Unity's reused character axis did not resolve the selector's other CDB row.");

                controller.CharacterAxis = 0;
                camera.aspect = 1216f / 2688f;
                controller.SetCamera(5);
                var unshiftedPosition = camera.transform.position;
                var unshiftedRotation = camera.transform.rotation;
                var unshiftedFov = camera.fieldOfView;
                var nativeTarget = expectedYaw * new Vector3(selector5.look_at_original_cm[0],
                    selector5.look_at_original_cm[1], selector5.look_at_original_cm[2]) / 100f;
                var target = new Vector3(-nativeTarget.x, nativeTarget.y, nativeTarget.z);
                var beforeFraming = camera.WorldToViewportPoint(target);
                var inStory = true;
                controller.ConfigureStoryFraming(() => inStory);
                controller.SetCamera(5);
                var afterFraming = camera.WorldToViewportPoint(target);
                Require(Mathf.Abs(beforeFraming.y - afterFraming.y - .12f) < .0001f &&
                    Mathf.Abs(beforeFraming.x - afterFraming.x) < .0001f &&
                    Quaternion.Angle(unshiftedRotation, camera.transform.rotation) < .001f &&
                    Mathf.Approximately(unshiftedFov, camera.fieldOfView),
                    "Manaka story framing must move the character down twelve percent without changing scale or rotation.");
                controller.SetCamera(0);
                controller.SetCamera(5);
                Require(Vector3.Distance(camera.WorldToViewportPoint(target), afterFraming) < .0001f,
                    "story framing must not accumulate across camera changes.");
                inStory = false;
                controller.SetCamera(5);
                Require(Vector3.Distance(camera.transform.position, unshiftedPosition) < .0001f,
                    "non-story framing must preserve the original camera.");
                foreach (var girl in new[] { 1, 2 })
                {
                    controller.CharacterAxis = girl;
                    controller.SetCamera(5);
                    var otherPosition = camera.transform.position;
                    var otherRotation = camera.transform.rotation;
                    var otherFov = camera.fieldOfView;
                    Require(document.TryGet(5, girl, out var otherPreset),
                        "heroine camera selector 5 did not resolve.");
                    var presetPosition = new Vector3(otherPreset.position_original_cm[0],
                        otherPreset.position_original_cm[1], otherPreset.position_original_cm[2]);
                    var presetTarget = new Vector3(otherPreset.look_at_original_cm[0],
                        otherPreset.look_at_original_cm[1], otherPreset.look_at_original_cm[2]);
                    var probe = otherPosition + camera.transform.forward *
                        (Vector3.Distance(presetPosition, presetTarget) / 100f);
                    var before = camera.WorldToViewportPoint(probe);
                    controller.ConfigureStoryFraming(() => true);
                    controller.SetCamera(5);
                    var after = camera.WorldToViewportPoint(probe);
                    var characterName = LovePlusCharacterAxes.CharacterNameFromPresentationAxis(girl);
                    var expectedDownwardFraction = characterName == "nene" ? 0f : .08f;
                    Require(Mathf.Abs(before.y - after.y - expectedDownwardFraction) < .0001f &&
                        Mathf.Abs(before.x - after.x) < .0001f &&
                        Quaternion.Angle(otherRotation, camera.transform.rotation) < .001f &&
                        Mathf.Approximately(otherFov, camera.fieldOfView),
                        "Rinko must move down eight percent and Nene retain her original height without changing scale or rotation.");
                    controller.SetCamera(0);
                    controller.SetCamera(5);
                    Require(Vector3.Distance(camera.WorldToViewportPoint(probe), after) < .0001f,
                        "heroine story framing must not accumulate across camera changes.");
                    controller.ConfigureStoryFraming(() => false);
                    controller.SetCamera(5);
                    Require(Vector3.Distance(otherPosition, camera.transform.position) < .0001f,
                        "heroine non-story framing must preserve the original camera.");
                }

                controller.CharacterAxis = 0;
                controller.SetCamera(16);
                Require(
                    Mathf.Approximately(
                        camera.fieldOfView,
                        LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                            17f, camera.aspect)),
                    "camSetType did not truncate the original fractional FOV before applying it.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(coordinateObject);
            }

            var sink = new RecordingCameraSink();
            var commands = LovePlusNativeCommands.CreateDefault(null, null, sink);
            var setRuntime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var setStatus = setRuntime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(26, "camSetType"),
                            NativeCall(26, "camSetType", Constant(0x1000a)),
                            NativeCall(26, "camSetType", Constant(0xffff))
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = OperationResult(0)
                        }
                    }
                }
            }, 0);
            Require(setStatus == ScenarioRuntimeStatus.Completed &&
                    setRuntime.ReturnValue == 1 &&
                    sink.SetSelectors.SequenceEqual(new[] { 10u, uint.MaxValue }),
                $"camSetType did not route its selector to the camera sink: status={setStatus}, " +
                $"error={setRuntime.Error}, selectors={string.Join(",", sink.SetSelectors)}.");

            var moveRuntime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var moveStatus = moveRuntime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(27, "camMoveType"),
                            NativeCall(27, "camMoveType", Constant(11)),
                            NativeCall(
                                27, "camMoveType", Constant(uint.MaxValue), Constant(12)),
                            NativeCall(27, "camMoveType", Constant(500), Constant(10))
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = OperationResult(0)
                        }
                    }
                }
            }, 0);
            Require(moveStatus == ScenarioRuntimeStatus.Completed &&
                    moveRuntime.ReturnValue == 2 &&
                    sink.Moves.Count == 3 &&
                    sink.Moves[0].Selector == 11 &&
                    sink.Moves[0].Duration ==
                        LovePlusCameraPresentationController.OriginalDefaultMoveDurationMilliseconds &&
                    sink.Moves[1].Selector == 12 &&
                    sink.Moves[1].Duration ==
                        LovePlusCameraPresentationController.OriginalDefaultMoveDurationMilliseconds &&
                    sink.Moves[2].Selector == 10 &&
                    sink.Moves[2].Duration == 500,
                "camMoveType did not preserve its default-duration/signed-duration/selector ABI or final call arity.");

            var panDurationSeconds =
                LovePlusCameraPresentationController.OriginalPanDurationMilliseconds / 1000f;
            var panFirstSide = LovePlusCameraPresentationController.OriginalPanEnvelope(panDurationSeconds * 0.25f);
            var panMiddle = LovePlusCameraPresentationController.OriginalPanEnvelope(panDurationSeconds * 0.5f);
            var panSecondSide = LovePlusCameraPresentationController.OriginalPanEnvelope(panDurationSeconds * 0.75f);
            Require(
                LovePlusCameraPresentationController.OriginalDefaultMoveDurationMilliseconds == 4000 &&
                Mathf.Approximately(LovePlusCameraPresentationController.OriginalMoveEnvelope(0.5f),
                    Mathf.Sin(Mathf.PI * 0.25f)) &&
                LovePlusCameraPresentationController.OriginalMoveEnvelope(1f) == 1f &&
                LovePlusCameraPresentationController.OriginalPanDurationMilliseconds == 2664 &&
                LovePlusCameraPresentationController.OriginalPanLookAtOffsetCentimeters == 20f &&
                panFirstSide > 0.999f && Mathf.Abs(panMiddle) < 0.003f && panSecondSide < -0.999f,
                "camPan no longer follows one full fixed-duration original sine cycle.");

            Require(
                LovePlusCameraPresentationController.PortableShakeDurationSeconds >= 0.4f &&
                LovePlusCameraPresentationController
                    .PortableShakeViewportOffset(0.05f).sqrMagnitude > 0f &&
                LovePlusCameraPresentationController
                    .PortableShakeViewportOffset(
                        LovePlusCameraPresentationController.PortableShakeDurationSeconds) ==
                    Vector2.zero,
                "camShake no longer produces a visible, bounded viewport oscillation.");

            var panRuntime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var panStatus = panRuntime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(30, "camShake"),
                            NativeCall(31, "camPan"),
                            NativeCall(31, "camPan", Constant(0x1000f))
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            }, 0);
            Require(
                panStatus == ScenarioRuntimeStatus.Completed &&
                sink.ShakeCount == 1 &&
                commands.GetImplementationStatus(31) ==
                    NativeCommandImplementationStatus.Verified &&
                sink.PanDelays.SequenceEqual(new[] { 0u, 15u }),
                "camPan did not preserve its default-zero/original-u16 delay ABI.");
        }

        private static void TestBackgroundSelectorLayoutAndCommands(string repository)
        {
            Require(
                Mathf.Approximately(
                    LovePlusBackgroundPresentationController.SourceRotationDegrees,
                    90f),
                "sideways source JPEGs must rotate counter-clockwise for upright Android output.");
            Require(
                LovePlusBackgroundPresentationController.CameraEffectOverscan >= 1.08f &&
                LovePlusBackgroundPresentationController
                    .ViewportOffsetToRenderTargetPixels(
                        new Vector2(0.1f, -0.05f), 1080f, 2400f) ==
                    new Vector2(108f, -120f),
                "static backgrounds do not reserve/apply viewport motion for camera effects.");
            var path = Path.Combine(
                repository, "resource", "animations", "runtime",
                "unity_backgrounds_v1.json");
            if (!File.Exists(path))
            {
                path = Path.Combine(
                    repository, "unity-assets", "bootstrap", "LovePlusDemo", "Runtime",
                    "unity_backgrounds_v1.json");
            }
            var document = LovePlusBackgroundDocument.FromJson(File.ReadAllText(path));
            var effectCameraObject = new GameObject(
                "Static Background Effect Camera",
                typeof(Camera));
            var effectBackgroundObject = new GameObject(
                "Static Background Effect Controller");
            var effectTarget = new RenderTexture(1080, 2400, 0);
            try
            {
                var effectCamera = effectCameraObject.GetComponent<Camera>();
                effectCamera.targetTexture = effectTarget;
                var effectBackground = effectBackgroundObject.AddComponent<
                    LovePlusBackgroundPresentationController>();
                effectBackground.Initialize(effectCamera, document);
                effectBackground.SetCameraEffectViewportOffset(
                    new Vector2(0.1f, -0.05f));
                Require(
                    effectBackground.CameraEffectViewportOffset ==
                        new Vector2(0.1f, -0.05f) &&
                    effectBackground.StaticBackgroundPixelOffset ==
                        new Vector2(108f, -120f),
                    "static background ignored the camera-effect viewport offset.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(effectBackgroundObject);
                UnityEngine.Object.DestroyImmediate(effectCameraObject);
                UnityEngine.Object.DestroyImmediate(effectTarget);
            }
            Require(document.selection_rows.Length == 1212 && document.resource_rows.Length == 1273,
                "background contract counts changed unexpectedly.");
            Require(document.TryResolve(55, 0, out var daytime) &&
                    daytime.SelectionRow == 221 && daytime.LogicalSelector == 55 &&
                    daytime.ContextMask == 0x11 &&
                    daytime.Resource.background_id == 10222 &&
                    daytime.Resource.asset == "bs_1031_90_01.jpg",
                "selector 55 did not resolve to its verified default-context background.");
            Require(document.TryResolve(55, 0x20, out var evening) &&
                    evening.SelectionRow == 221 && evening.LogicalSelector == 55 &&
                    evening.ContextMask == 0x21 &&
                    evening.Resource.background_id == 10222 &&
                    evening.Resource.asset == "bs_1031_90_01.jpg",
                "selector 55 did not preserve the recovered time-slot option axis.");
            Require(document.TryResolve(
                        11, 0x02, 0x10, 0x11, null, out var userConfirmedBackground) &&
                    userConfirmedBackground.SelectionRow == 174 &&
                    userConfirmedBackground.LogicalSelector == 11 &&
                    userConfirmedBackground.ContextMask == 0x12 &&
                    userConfirmedBackground.Resource.background_id == 10175 &&
                    userConfirmedBackground.Resource.asset == "bs_0022_90_00.jpg",
                "setBackGround(0x02,0x10,0x0b) no longer matches the user-confirmed original image.");
            Require(document.TryResolve(
                        133, 0x10, 0u,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        null,
                        out var p000SchoolArea) &&
                    p000SchoolArea.SelectionRow == 684 &&
                    p000SchoolArea.LogicalSelector == 133 &&
                    p000SchoolArea.ContextMask == 0x12 &&
                    p000SchoolArea.Resource.background_id == 10685 &&
                    p000SchoolArea.Resource.asset == "bs_5000_10_00.jpg",
                "p000 setBackGround(0x10,133) no longer matches the verified original final background ID.");
            Require(document.TryResolveImageVariant(10934, 1, out var schoolGatePeople) &&
                    schoolGatePeople.background_id == 10934 &&
                    schoolGatePeople.asset == "bs_7070_00_01.jpg" &&
                    document.TryResolveImageVariant(10934, 0, out var schoolGateBase) &&
                    schoolGateBase.asset == "bs_7070_00_00.jpg",
                "native image_resource_lookup variant overrides were not preserved.");
            Require(document.TryResolve(10015, 0, out var generatedId) &&
                    generatedId.SelectionRow == -1 &&
                    generatedId.LogicalSelector == 10015 &&
                    generatedId.Resource.asset == "bs_0050_00_00.jpg",
                "explicit generated background ID 10015 was incorrectly rebound through BGParam.");
            Require(document.TryResolve(
                        10027, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        out var fixedSpringPark) &&
                    fixedSpringPark.SelectionRow == -1 &&
                    fixedSpringPark.Resource.background_id == 10027 &&
                    fixedSpringPark.Resource.asset == "bs_0000_00_00.jpg" &&
                    document.TryResolve(
                        10030, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(0),
                        out var fixedSummerPark) &&
                    fixedSummerPark.SelectionRow == -1 &&
                    fixedSummerPark.Resource.background_id == 10030 &&
                    fixedSummerPark.Resource.asset == "bs_0000_10_00.jpg",
                "explicit background IDs changed when the runtime season differed.");
            Require(document.TryResolve(
                        10030, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        out var summerOpening) &&
                    summerOpening.SelectionRow == -1 &&
                    summerOpening.ContextMask == 0x12 &&
                    summerOpening.Resource.background_id == 10030 &&
                    summerOpening.Resource.asset == "bs_0000_10_00.jpg" &&
                    document.TryResolve(
                        10047, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        out var summerStation) &&
                    summerStation.SelectionRow == -1 &&
                    summerStation.ContextMask == 0x12 &&
                    summerStation.Resource.background_id == 10047 &&
                    summerStation.Resource.asset == "bs_0001_10_00.jpg",
                "explicit summer p000 background IDs did not remain exact.");
            Require(document.TryResolve(
                        467, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        out var scriptApartment) &&
                    scriptApartment.SelectionRow == -1 &&
                    scriptApartment.Resource.background_id == 11078 &&
                    scriptApartment.Resource.status == "dynamic_special" &&
                    document.TryResolve(
                        488, 0,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        out var scriptRoomStyle) &&
                    scriptRoomStyle.SelectionRow == -1 &&
                    scriptRoomStyle.Resource.background_id == 11104 &&
                    scriptRoomStyle.Resource.status == "dynamic_special",
                "script/p000 special selectors were incorrectly treated as BGParam row indices.");
            Require(document.TryResolve(486, 0, out var special486) &&
                    special486.Resource.background_id == 11103 &&
                    document.TryResolve(487, 0, out var special487) &&
                    special487.Resource.background_id == 11105 &&
                    document.TryResolve(8003, 0, out var special8003) &&
                    special8003.Resource.background_id == 25003 &&
                    document.TryResolve(9000, 0, out var special9000) &&
                    special9000.Resource.background_id == 30000 &&
                    document.TryResolve(11078, 0, out var generatedSpecial) &&
                    generatedSpecial.Resource.background_id == 11078 &&
                    generatedSpecial.Resource.status == "dynamic_special",
                "stateless native special background families did not preserve their generated IDs.");
            Require(document.TryResolve(5131, 0, out var extendedSelector) &&
                    extendedSelector.LogicalSelector == 5131 &&
                    extendedSelector.SelectionRow == 1170 &&
                    extendedSelector.Resource.background_id == 20155 &&
                    extendedSelector.Resource.asset == "bs_10490_90_00.jpg",
                "extended script selector 5131 did not use the original BGParam 467..637 alias domain.");

            var selectedRoom = new LovePlusBackgroundRuntimeState(roomStyle: 1);
            Require(!document.TryResolve(
                        489, 0x40,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(0),
                        null,
                        out _) &&
                    document.TryResolve(
                        489, 0x40,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(0),
                        selectedRoom,
                        out var springRoom) &&
                    springRoom.SelectionRow == -1 &&
                    springRoom.ContextMask == 0x41 &&
                    springRoom.Resource.background_id == 11034 &&
                    springRoom.Resource.asset == "bg_0001_02.jpg" &&
                    document.TryResolve(
                        489, 0x40,
                        LovePlusDemoStoryFlow.OpeningBackgroundContextMask(1),
                        selectedRoom,
                        out var summerRoom) &&
                    summerRoom.ContextMask == 0x42 &&
                    summerRoom.Resource.background_id == 11038 &&
                    summerRoom.Resource.asset == "bg_0001_12.jpg",
                "selector 489 did not preserve room style, seasonal variant, and time slot.");

            var nativeState = new LovePlusBackgroundRuntimeState(
                roomStyle: 2, state0: 2, state1: 1, state2: 0);
            var nativeRoom0 = new LovePlusBackgroundRuntimeState(roomStyle: 0);
            var nativeRoom1 = new LovePlusBackgroundRuntimeState(roomStyle: 1);
            Require(document.TryResolve(37, 0, 0x11, nativeState, out var state37) &&
                    state37.Resource.background_id == 10112 &&
                    document.TryResolve(168, 0, 0x11, nativeRoom0, out var room168Style0) &&
                    room168Style0.Resource.background_id == 10098 &&
                    document.TryResolve(168, 0, 0x11, nativeRoom1, out var room168Style1) &&
                    room168Style1.Resource.background_id == 10097 &&
                    document.TryResolve(168, 0, 0x11, nativeState, out var room168) &&
                    room168.Resource.background_id == 10099 &&
                    document.TryResolve(169, 0, 0x11, nativeRoom0, out var room169Style0) &&
                    room169Style0.Resource.background_id == 10101 &&
                    document.TryResolve(169, 0, 0x11, nativeRoom1, out var room169Style1) &&
                    room169Style1.Resource.background_id == 10100 &&
                    document.TryResolve(169, 0, 0x11, nativeState, out var room169Style2) &&
                    room169Style2.Resource.background_id == 10102 &&
                    document.TryResolve(219, 0, 0x11, nativeRoom0, out var room219Style0) &&
                    room219Style0.Resource.background_id == 10104 &&
                    document.TryResolve(219, 0, 0x11, nativeRoom1, out var room219Style1) &&
                    room219Style1.Resource.background_id == 10103 &&
                    document.TryResolve(219, 0, 0x11, nativeState, out var room219Style2) &&
                    room219Style2.Resource.background_id == 10105 &&
                    document.TryResolve(221, 0, 0x11, nativeState, out var state221) &&
                    state221.Resource.background_id == 10121 &&
                    document.TryResolve(483, 0, 0x11, nativeState, out var state483) &&
                    state483.Resource.background_id == 11096 &&
                    document.TryResolve(116, 0, 0x421, nativeState, out var context116) &&
                    context116.Resource.background_id == 10464 &&
                    document.TryResolve(142, 0, 0x211, nativeState, out var context142) &&
                    context142.Resource.background_id == 10724 &&
                    document.TryResolve(490, 0, 0x111, nativeState, out var context490) &&
                    context490.Resource.background_id == 11064,
                "state/context-dependent native background selectors diverged from the ARM formulas.");

            var backgroundCameraObject = new GameObject("LovePlus background smoke camera");
            var backgroundControllerObject = new GameObject("LovePlus background smoke controller");
            try
            {
                var backgroundCamera = backgroundCameraObject.AddComponent<Camera>();
                var backgroundController = backgroundControllerObject.AddComponent<
                    LovePlusBackgroundPresentationController>();
                backgroundController.Initialize(backgroundCamera, document);
                var contentRootCandidate = new[]
                    {
                        Path.Combine(repository, "Builds", "LovePlusContent", "v1"),
                        Path.Combine(repository, "resource", "runtime-content", "v1"),
                        Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT"),
                        Path.Combine(repository, "resource")
                    }
                    .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
                    ?? Path.Combine(repository, "Builds", "LovePlusContent", "v1");
                var contentScan = LovePlusExternalContentScanner.ScanFast(contentRootCandidate);
                Require(
                    LovePlusBackgroundContentLibrary.TryCreate(
                        contentScan, out var backgroundLibrary, out _) &&
                    backgroundLibrary != null,
                    "external background library could not be loaded for script-bank presentation.");
                backgroundController.ConfigureExternalContent(backgroundLibrary);
                backgroundController.ConfigureRuntimeContext(
                    LovePlusDemoStoryFlow.OpeningBackgroundContextMask(0));
                backgroundController.ConfigureRoomStyle(1);
                backgroundController.SetBackground(489, 0x40);
                Require(backgroundController.Current.Resource.background_id == 11034 &&
                        backgroundController.Current.Resource.asset == "bg_0001_02.jpg",
                    "presentation controller did not pass selected room state to the resolver.");
                backgroundController.SetBackground(467, 0);
                Require(backgroundController.Current.Resource.background_id == 11078 &&
                        backgroundController.Current.Resource.status == "dynamic_special",
                    "presentation controller substituted a BGParam JPEG for special selector 467.");
                backgroundController.SetBackground(488, 0);
                Require(backgroundController.Current.Resource.background_id == 11104 &&
                        backgroundController.Current.Resource.status == "dynamic_special",
                    "presentation controller could not apply p000 room-selection background 488.");
                var backgroundRenderer = backgroundCameraObject.GetComponentInChildren<SpriteRenderer>();
                Require(backgroundRenderer.sprite != null &&
                        backgroundRenderer.sharedMaterial.GetColor("_Color") == Color.black &&
                        !backgroundController.IsLoading,
                    "original solid black background 11104 must render immediately without dynamic loading.");
                backgroundController.SetBackground(11105, 0);
                Require(backgroundRenderer.sprite != null &&
                        backgroundRenderer.sharedMaterial.GetColor("_Color") == Color.white &&
                        !backgroundController.IsLoading,
                    "original solid white background 11105 must render immediately without dynamic loading.");
                backgroundController.SetBackground(488, 0);
                backgroundController.SetBackground(5131, 0);
                Require(backgroundController.Current.Resource.background_id == 20155 &&
                        backgroundRenderer.sharedMaterial.GetColor("_Color") == Color.white,
                    "presentation controller could not apply extended background selector 5131.");
                backgroundController.SetBackground(uint.MaxValue, 0);
                Require(backgroundController.Current == null,
                    "background selector -1 did not clear the current background like the original runtime.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(backgroundControllerObject);
                UnityEngine.Object.DestroyImmediate(backgroundCameraObject);
            }

            var sink = new RecordingBackgroundSink();
            var commands = LovePlusNativeCommands.CreateDefault(null, null, null, sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(55, "setBackGround", Constant(1), Constant(32), Constant(55))
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Completed &&
                    sink.Selector == 55 && sink.OptionMask0 == 32 &&
                    sink.OptionMask1 == 1 && sink.OptionMask == 33,
                "setBackGround did not preserve both optional masks and the final selector argument.");
        }

        private static void TestFashionSelectorLayoutAndCommands(string repository)
        {
            Require(
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(0) == 0 &&
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(1) == 2 &&
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(2) == 1 &&
                LovePlusCharacterAxes.CharacterNameFromPresentationAxis(0) == "manaka" &&
                LovePlusCharacterAxes.CharacterNameFromPresentationAxis(1) == "nene" &&
                LovePlusCharacterAxes.CharacterNameFromPresentationAxis(2) == "rinko",
                "Story girl order was incorrectly treated as presentation character order.");
            var path = Path.Combine(
                repository, "resource", "models", "runtime", "unity_fashion_v1.json");
            var document = LovePlusFashionDocument.FromJson(File.ReadAllText(path));
            Require(document.resources.Length == 996 && document.characters.Length == 3,
                "fashion contract counts changed unexpectedly.");
            Require(document.TryResolveCloth(0, 83, 0, out var cloth) &&
                    cloth.Resource.physical_package == 322 &&
                    cloth.Resource.descriptor_type == "MDL " &&
                    cloth.Resource.descriptor_name == "m_01_006.mdl" &&
                    cloth.Resource.geometry_action == "model_geometry" &&
                    cloth.Resource.model_bases.SequenceEqual(new[] { "m_01_006" }) &&
                    cloth.Record.linked_leg_selector == 660 &&
                    cloth.LinkedLegResource.physical_package == 718 &&
                    cloth.LinkedLegResource.descriptor_type == "MDL " &&
                    cloth.LinkedLegResource.descriptor_name == "m_04_000_06.mdl" &&
                    cloth.LinkedLegResource.model_bases.SequenceEqual(
                        new[] { "m_04_000_06" }) &&
                    cloth.DemoVariant.unity_resource_path.EndsWith(
                        "manaka_selector_083_t028_animated", StringComparison.Ordinal),
                "Manaka selector 83 did not preserve its exact MDL descriptors, " +
                "resources, linked leg, and portable demo binding.");
            Require(
                document.TryResolveCloth(0, 83, 1, out var clothVariant) &&
                clothVariant.VariantAuxResource != null &&
                clothVariant.VariantAuxResource.resource_id == 0x01490000u &&
                clothVariant.VariantAuxResource.physical_package == 321 &&
                clothVariant.VariantAuxResource.descriptor_type == "PACKAGE" &&
                clothVariant.VariantAuxResource.geometry_action ==
                    "texture_change_auxiliary_package",
                "Manaka selector 83 variant 1 did not preserve the original " +
                "auxiliary package resource.");
            Require(document.TryResolveCloth(0, 78, 0, out var manakaUniform) &&
                    manakaUniform.Resource.physical_package == 314 &&
                    manakaUniform.Resource.descriptor_type == "MDL " &&
                    manakaUniform.Resource.model_bases.SequenceEqual(
                        new[] { "m_01_001" }) &&
                    manakaUniform.Record.linked_leg_selector == 678 &&
                    manakaUniform.LinkedLegResource.physical_package == 720 &&
                    manakaUniform.LinkedLegResource.geometry_action ==
                        "model_geometry" &&
                    manakaUniform.LinkedLegResource.model_bases.SequenceEqual(
                        new[] { "m_04_001_06" }) &&
                    manakaUniform.DemoVariant.unity_resource_path.EndsWith(
                        "manaka_selector_078_animated",
                        StringComparison.Ordinal) &&
                    manakaUniform.DemoVariant.external_component_ids.SequenceEqual(
                        new[]
                        {
                            "Package_00314/m_01_001",
                            "Package_00720/m_04_001_06",
                            "Package_00720/m_04_001_05",
                            "Package_00718/m_04_000_04",
                            "Package_00718/m_04_000_03",
                            "Package_00718/m_04_000_02",
                            "Package_00718/m_04_000_01",
                            "Package_00718/m_04_000_00"
                        }) &&
                    LovePlusDemoBootstrap
                        .ResolveEmbeddedFashionReplacementRoles(manakaUniform)
                        .SequenceEqual(
                            new[]
                            {
                                "body", "lower_06", "lower_05", "lower_04",
                                "lower_03", "lower_02", "lower_01", "lower_00"
                            }),
                "Manaka selector 78 did not preserve its FSP state and " +
                "verified summer-uniform slot composition.");
            Require(document.TryResolveCloth(0, 77, 0, out var manakaWinterUniform) &&
                    manakaWinterUniform.Resource.physical_package == 313 &&
                    manakaWinterUniform.Record.linked_leg_selector == 678 &&
                    manakaWinterUniform.DemoVariant.unity_resource_path.EndsWith(
                        "manaka_selector_077_animated",
                        StringComparison.Ordinal) &&
                    manakaWinterUniform.DemoVariant.external_component_ids.SequenceEqual(
                        new[]
                        {
                            "Package_00313/m_01_000",
                            "Package_00720/m_04_001_06",
                            "Package_00720/m_04_001_05",
                            "Package_00718/m_04_000_04",
                            "Package_00718/m_04_000_03",
                            "Package_00718/m_04_000_02",
                            "Package_00718/m_04_000_01",
                            "Package_00718/m_04_000_00"
                        }),
                "Manaka selector 77 did not preserve its verified winter-uniform " +
                "slot composition.");
            Require(document.TryResolveCloth(2, 160, 0, out var rinkoUniform) &&
                    rinkoUniform.Resource.physical_package == 1585 &&
                    rinkoUniform.Resource.model_bases.SequenceEqual(new[] { "r_01_000" }) &&
                    rinkoUniform.Record.linked_leg_selector == 783 &&
                    rinkoUniform.LinkedLegResource.physical_package == 2007 &&
                    rinkoUniform.DemoVariant.unity_resource_path.EndsWith(
                        "rinko_selector_160_animated", StringComparison.Ordinal) &&
                    rinkoUniform.DemoVariant.replacement_roles.SequenceEqual(
                        new[]
                        {
                            "body", "lower_06", "lower_05", "lower_04",
                            "lower_03", "lower_02", "lower_01", "lower_00"
                        }) &&
                    rinkoUniform.DemoVariant.external_component_ids.SequenceEqual(
                        new[]
                        {
                            "Package_01585/r_01_000",
                            "Package_02007/r_04_012_06",
                            "Package_01989/r_04_000_05",
                            "Package_01989/r_04_000_04",
                            "Package_01989/r_04_000_03",
                            "Package_01989/r_04_000_02",
                            "Package_01989/r_04_000_01",
                            "Package_01989/r_04_000_00"
                        }) &&
                    LovePlusDemoBootstrap
                        .ResolveEmbeddedFashionReplacementRoles(rinkoUniform)
                        .SequenceEqual(
                            new[]
                            {
                                "body", "lower_06", "lower_05", "lower_04",
                                "lower_03", "lower_02", "lower_01", "lower_00"
                            }),
                "Rinko selector 160 did not resolve its FSP base-uniform family.");
            Require(document.TryResolveCloth(2, 161, 0, out var rinkoSummerUniform) &&
                    rinkoSummerUniform.Resource.physical_package == 1586 &&
                    rinkoSummerUniform.Record.linked_leg_selector == 783 &&
                    rinkoSummerUniform.DemoVariant.unity_resource_path.EndsWith(
                        "rinko_selector_161_animated", StringComparison.Ordinal) &&
                    rinkoSummerUniform.DemoVariant.replacement_roles.SequenceEqual(
                        new[]
                        {
                            "body", "lower_06", "lower_05", "lower_04",
                            "lower_03", "lower_02", "lower_01", "lower_00"
                        }) &&
                    rinkoSummerUniform.DemoVariant.external_component_ids.SequenceEqual(
                        new[]
                        {
                            "Package_01586/r_01_001",
                            "Package_02007/r_04_012_06",
                            "Package_01989/r_04_000_05",
                            "Package_01989/r_04_000_04",
                            "Package_01989/r_04_000_03",
                            "Package_01989/r_04_000_02",
                            "Package_01989/r_04_000_01",
                            "Package_01989/r_04_000_00"
                        }) &&
                    LovePlusDemoBootstrap
                        .ResolveEmbeddedFashionReplacementRoles(
                            rinkoSummerUniform)
                        .SequenceEqual(
                            new[]
                            {
                                "body", "lower_06", "lower_05", "lower_04",
                                "lower_03", "lower_02", "lower_01", "lower_00"
                            }) &&
                    rinkoSummerUniform.DemoVariant.required_mp3_equip == -1 &&
                    string.IsNullOrEmpty(
                        rinkoSummerUniform.DemoVariant
                            .accessory_resource_path) &&
                    rinkoSummerUniform.DemoVariant
                        .accessory_host_bone_slot == -1,
                "Rinko selector 161 did not preserve the original k000 summer composite.");
            Require(document.TryResolveCloth(1, 252, 0, out var neneSelector252) &&
                    neneSelector252.Resource.physical_package == 985 &&
                    neneSelector252.Resource.model_bases.SequenceEqual(new[] { "n_01_010" }) &&
                    neneSelector252.Record.linked_leg_selector == 887 &&
                    neneSelector252.DemoVariant.required_item_selectors
                        .Length == 0 &&
                    neneSelector252.DemoVariant.external_component_ids
                        .SequenceEqual(
                            new[]
                            {
                                "Package_00985/n_01_010",
                                "Package_01397/n_04_022_06",
                                "Package_01371/n_04_000_05",
                                "Package_01371/n_04_000_04",
                                "Package_01371/n_04_000_03",
                                "Package_01371/n_04_000_02",
                                "Package_01371/n_04_000_01",
                                "Package_01371/n_04_000_00"
                            }) &&
                    neneSelector252.DemoVariant.unity_resource_path.EndsWith(
                        "nene_selector_252_animated", StringComparison.Ordinal) &&
                    string.IsNullOrEmpty(
                        neneSelector252.DemoVariant.accessory_resource_path) &&
                    neneSelector252.DemoVariant.accessory_host_bone_slot == -1,
                "Nene selector 252 did not preserve its descriptor while " +
                "resolving the implicit item 8 DIXIES composition.");
            Require(
                document.TryGetCoordinateBodyFallback(0, false, out var manakaFallback) &&
                manakaFallback == 77 &&
                document.TryGetCoordinateBodyFallback(1, false, out var rinkoFallback) &&
                rinkoFallback == 160 &&
                document.TryGetCoordinateBodyFallback(2, true, out var neneOuterFallback) &&
                neneOuterFallback == 282,
                "Original coordinate body fallback selectors were not exposed.");
            Require(
                document.TryGetMp3EquipmentRule(1, 2, out var rinkoMp3Rule) &&
                rinkoMp3Rule.item_selector == 389 &&
                rinkoMp3Rule.item_action == "add" &&
                rinkoMp3Rule.body_selector_remaps.Any(value =>
                    value.from_selector == 164 && value.to_selector == 160),
                "Original Rinko MP3=2 item/resource rule was not exposed.");
            Require(
                document.TryGetClothImplicitItems(160, out var rinko160Items) &&
                rinko160Items.SequenceEqual(new[] { 389 }) &&
                document.TryGetClothImplicitItems(161, out var rinko161Items) &&
                rinko161Items.SequenceEqual(new[] { 389, 7 }) &&
                document.TryGetClothImplicitItems(252, out var nene252Items) &&
                nene252Items.SequenceEqual(new[] { 8 }),
                "code.bin cloth implicit-item lookup was not exposed.");
            var coordinateResolver = new LovePlusFashionCoordinateResolver(
                document);
            var portableContext19 = coordinateResolver.Resolve(0, 19, 0);
            var conditionalContext19 = coordinateResolver.Resolve(
                0,
                19,
                0,
                new LovePlusFashionCoordinateEnvironment
                {
                    UseContext19ConditionalBranch = true
                });
            var dateContext7 = coordinateResolver.Resolve(
                1,
                7,
                0,
                new LovePlusFashionCoordinateEnvironment
                {
                    Context7DateVariant = 1
                });
            Require(
                portableContext19.Resolved &&
                portableContext19.Assignments.Single().Selector == 106 &&
                conditionalContext19.Assignments.Single().Selector == 487 &&
                dateContext7.Assignments.Single().Selector == 410 &&
                dateContext7.Assignments.Single().Variant == 1 &&
                coordinateResolver.Resolve(0, 19, 7).Locked &&
                coordinateResolver.Resolve(0, 0x101, 0).Context == 1 &&
                !coordinateResolver.Resolve(0, 0x121, 0).Resolved,
                "Pure fashionCoordinate resolver did not preserve u8 context, " +
                "lock, portable/conditional, or date-variant behavior.");
            Require(
                document.TryResolveItemVisual(2, 8, out var neneCap) &&
                neneCap.status == "resolved" &&
                neneCap.replacement_role == "head_accessory" &&
                neneCap.model_base == "n_i_head_005_00" &&
                neneCap.physical_package == 2309 &&
                neneCap.logical_mesh_ids.SequenceEqual(new[] { 521 }) &&
                document.TryResolveItemVisual(1, 389, out var rinkoMp3) &&
                rinkoMp3.status == "resolved" &&
                rinkoMp3.replacement_role == "neck_accessory" &&
                rinkoMp3.model_base == "r_i_neck_027_00" &&
                rinkoMp3.physical_package == 2422 &&
                rinkoMp3.portable_visual_status == "ready" &&
                rinkoMp3.portable_host_bone_slot == -1 &&
                rinkoMp3.portable_source_role == "neck_accessory" &&
                rinkoMp3.unity_resource_path.EndsWith(
                    "rinko_item_r_i_neck_027_00",
                    StringComparison.Ordinal) &&
                document.TryResolveItemVisual(1, 6, out var rinkoHand006) &&
                rinkoHand006.status == "resolved" &&
                rinkoHand006.model_base == "r_i_hand_005_00" &&
                rinkoHand006.portable_visual_status == "ready" &&
                rinkoHand006.portable_host_bone_slot == 203 &&
                rinkoHand006.portable_pose_resource_path.EndsWith(
                    "m_hand006", StringComparison.Ordinal) &&
                document.TryResolveItemVisual(0, 369, out var manakaHand007) &&
                manakaHand007.status == "resolved" &&
                manakaHand007.model_base == "m_i_hand_067_00" &&
                manakaHand007.physical_package == 2241 &&
                document.TryResolveItemVisual(0, 324, out var manakaNeck004) &&
                manakaNeck004.status == "resolved" &&
                manakaNeck004.model_base == "m_i_neck_016_00" &&
                manakaNeck004.physical_package == 2406 &&
                document.TryResolveItemVisual(0, 30, out var manakaHand) &&
                manakaHand.status == "resolved" &&
                manakaHand.replacement_role == "hand_accessory" &&
                manakaHand.model_base == "m_i_hand_023_00" &&
                manakaHand.physical_package == 2162 &&
                manakaHand.portable_host_bone_slot == 203,
                "Original dense item resource table did not preserve exact " +
                "model/non-model descriptors.");
            Require(
                document.TryResolveItemVisual(1, 140, out var crossAxisItem) &&
                crossAxisItem.status == "non_model_family" &&
                !crossAxisItem.record_axis_matches_story_girl &&
                string.IsNullOrEmpty(crossAxisItem.model_base) &&
                document.TryResolveItemVisual(0, 80, out var stateOnlyItem) &&
                stateOnlyItem.status == "resolved" &&
                stateOnlyItem.model_base == "i_obj_019_00" &&
                stateOnlyItem.replacement_role == "object_prop",
                "Item field_06 was incorrectly used as a hard girl filter, " +
                "or the exact dense item resource table was ignored.");

            var fashionObject = new GameObject("LovePlus fashion composite smoke");
            try
            {
                var controller = fashionObject.AddComponent<
                    LovePlusFashionPresentationController>();
                controller.Initialize(document);
                controller.InitializeCharacter(0);
                controller.InitializeCharacter(1);
                controller.InitializeCharacter(2);
                Require(
                    !controller.TryGetHairSelector(0, out var manakaHair) &&
                    !controller.TryGetHairSelector(1, out var rinkoHair) &&
                    !controller.TryGetHairSelector(2, out var neneHair) &&
                    document.TryGetInitialAppearance(0, out var manakaBase) &&
                    manakaBase.hair_model_base == "m_00_000" &&
                    document.TryGetInitialAppearance(1, out var rinkoBase) &&
                    rinkoBase.hair_model_base == "r_00_200" &&
                    document.TryGetInitialAppearance(2, out var neneBase) &&
                    neneBase.hair_model_base == "n_00_100",
                    "Direct base hair was replaced by a Fashion selector " +
                    "during character startup.");
                Require(
                    document.TryGetFashionHairDefault(0, out var manakaDefault) &&
                    manakaDefault.hair_selector == 0 &&
                    document.TryGetFashionHairDefault(1, out var rinkoDefault) &&
                    rinkoDefault.hair_selector == 45 &&
                    document.TryGetFashionHairDefault(2, out var neneDefault) &&
                    neneDefault.hair_selector == 61 &&
                    document.TryResolveHair(0, 6, 2, out var manakaHairResolution) &&
                    manakaHairResolution.Selector == 6 &&
                    document.TryResolveHair(2, 6, 0, out var rinkoHairResolution) &&
                    rinkoHairResolution.Selector == 49 &&
                    document.TryResolveHair(1, 6, 1, out var neneHairResolution) &&
                    neneHairResolution.Selector == 67,
                    "Fashion lazy defaults or hair tuple lookup no longer " +
                    "match the original FSP tables.");
                controller.SetHair(6, null, 1);
                Require(
                    controller.TryGetHairSelector(1, out rinkoHair) &&
                    rinkoHair == 49,
                    "Single-parameter fashionSetHairType did not preserve " +
                    "Rinko field_04 and resolve field_02=6.");
                controller.ResetCharacter(1);
                Require(
                    !controller.TryGetHairSelector(1, out rinkoHair),
                    "Character reset incorrectly selected the Fashion " +
                    "fallback instead of preserving direct base hair.");
                var visualRequests = new List<LovePlusFashionResolution>();
                var visualStates = new List<LovePlusFashionVisualState>();
                var committedStates = new List<LovePlusCommittedFashionState>();
                var itemVisualStates =
                    new List<LovePlusFashionItemVisualState>();
                controller.VisualVariantRequested += visualRequests.Add;
                controller.VisualStateRequested += visualStates.Add;
                controller.FashionCommitted += committedStates.Add;
                controller.ItemVisualStateRequested += itemVisualStates.Add;
                controller.AddItem(30, 0);
                controller.AddItem(40, 0);
                controller.AddItem(43, 0);
                controller.AddItem(126, 0);
                var itemSlots = controller.CaptureItemVisualState(0);
                Require(
                    itemSlots.ItemSlots.Take(4).All(value => !value.HasValue) &&
                    itemSlots.ItemSlots[4] == 126 &&
                    itemSlots.ItemSlots[5] == 40 &&
                    itemSlots.ItemSlots[6] == 43 &&
                    itemSlots.ActiveItems.SequenceEqual(
                        new uint[] { 126, 40, 43 }),
                    "fashionAddItem did not preserve original slots 4..6 " +
                    "or full-slot replacement behavior.");
                controller.RemoveItem(40, 0);
                Require(
                    !controller.CaptureItemVisualState(0).ItemSlots[5]
                        .HasValue,
                    "fashionRemoveItem did not clear the matching owner slot.");
                controller.ClearItems(0);
                Require(
                    controller.CaptureItemVisualState(0).ActiveItems.Count == 0 &&
                    itemVisualStates.Count == 6,
                    "fashionClearItem did not clear all owner item slots or " +
                    "publish the item-only visual state.");
                var duplicateItems = controller.CaptureCoordinateAppearance(0);
                duplicateItems.Items[0] = duplicateItems.Items[4] = 30;
                controller.ApplyArchivedDateAppearance(0, duplicateItems);
                controller.RemoveItem(0x1001e, 0);
                Require(controller.CaptureCoordinateAppearance(0).Items.SequenceEqual(
                    new[] { -1, -1, -1, -1, 30, -1, -1 }),
                    "fashionRemoveItem must narrow to s16 and clear the first matching slot.");
                controller.AddItem(0x18000, 0);
                controller.AddItem(0x17fff, 0);
                controller.AddItem(0x1ffff, 0);
                Require(controller.CaptureCoordinateAppearance(0).Items.Skip(4).SequenceEqual(
                    new[] { 30, -32768, 32767 }) &&
                    controller.CaptureItemVisualState(0).ActiveItems.SequenceEqual(new[] { 30u }),
                    "Fashion must retain both signed raw slots and leave the -1 sentinel empty.");
                controller.ClearItems(0);
                itemVisualStates.Clear();
                controller.AddItem(30, 0);
                controller.SetCloth(78, 0, 0);
                Require(
                    visualRequests.Count == 0 && visualStates.Count == 0 &&
                    controller.CaptureItemVisualState(0).ActiveItems.Count == 0,
                    "fashionSetCloth published before the original on commit " +
                    "or retained manual item slots 4..6.");
                controller.Commit(0);
                Require(visualRequests.Count == 1 &&
                        visualStates.Count == 1 &&
                        visualRequests[0].CharacterAxis == 0 &&
                        visualRequests[0].Selector == 78,
                    "on did not publish the pending Manaka fashion state.");
                visualRequests.Clear();
                visualStates.Clear();
                controller.SetCloth(252, 0, 2);
                Require(
                    controller.CaptureItemVisualState(2).ItemSlots[4] == 8,
                    "fashionSetCloth(252) did not insert code.bin implicit item 8.");
                controller.AddItem(8, 2);
                controller.AddItem(8, 2);
                Require(visualRequests.Count == 0 && visualStates.Count == 0,
                    "pending Nene cloth/item state published before on.");
                controller.Commit(2);
                Require(visualRequests.Count == 1 &&
                        visualStates.Count == 1 &&
                        visualStates[0].ActiveItems.Contains(8u) &&
                        visualRequests[0].CharacterAxis == 1 &&
                        visualRequests[0].Selector == 252,
                    "on did not commit the Nene cloth 252 + item 8 composite.");
                visualRequests.Clear();
                visualStates.Clear();
                controller.RemoveItem(8, 2);
                Require(
                    visualStates.Count == 1 &&
                    !visualStates[0].ActiveItems.Contains(8u),
                    "fashionRemoveItem retained the committed Nene accessory.");
                visualStates.Clear();
                controller.AddItem(8, 2);
                Require(
                    visualStates.Count == 1 &&
                    visualStates[0].ActiveItems.Contains(8u),
                    "fashionAddItem did not restore the committed Nene accessory.");
                visualStates.Clear();
                controller.ClearItems(2);
                Require(
                    visualStates.Count == 1 &&
                    !visualStates[0].ActiveItems.Contains(8u),
                    "fashionClearItem retained the committed Nene accessory.");
                visualRequests.Clear();
                visualStates.Clear();
                committedStates.Clear();
                controller.SetMp3Equip(0, 1);
                controller.SetCloth(161, 0, 1);
                controller.Commit(1);
                Require(
                    visualRequests.Count == 1 &&
                    visualRequests[0].Selector == 165 &&
                    visualStates.Count == 1 &&
                    visualStates[0].Resolution.Selector == 165 &&
                    committedStates.Count == 1 &&
                    committedStates[0].Resolution.Selector == 165 &&
                    committedStates[0].HairColor.SequenceEqual(
                        new uint[] { 38, 38, 51 }) &&
                    committedStates[0].SuntanMode == 0 &&
                    committedStates[0].ActiveItems.Count == 0 &&
                    !controller.TryGetHairSelector(1, out rinkoHair),
                    "MP3=0 did not apply the original 161->165 body remap, " +
                    "item 389 removal, or direct base appearance state.");
                Require(
                    LovePlusExternalModelCommandSession
                        .RequiresEmbeddedSlotComposition(
                            committedStates.Single()),
                    "Rinko MP3 remap selector 165 did not retain its FSP " +
                    "portable component composition.");
                visualRequests.Clear();
                visualStates.Clear();
                committedStates.Clear();
                controller.SetHair(6, null, 1);
                Require(
                    controller.TryGetHairSelector(1, out rinkoHair) &&
                    rinkoHair == 49 &&
                    visualStates.Count == 1 &&
                    committedStates.Count == 1 &&
                    committedStates[0].Resolution.Selector == 165 &&
                    committedStates[0].HairResolution?.Selector == 49 &&
                    committedStates[0].HairResolution?.Resource.model_bases
                        .SequenceEqual(new[] { "r_00_206" }) == true &&
                    !LovePlusExternalModelCommandSession
                        .RequiresEmbeddedSlotComposition(
                            committedStates[0]),
                    "fashionSetHairType resolved Rinko selector 49 but did " +
                    "not republish a composable external visual/model state.");
                visualStates.Clear();
                committedStates.Clear();
                itemVisualStates.Clear();
                controller.SetMp3Equip(2, 1);
                Require(
                    visualRequests.Count == 0 &&
                    visualStates.Count == 1 &&
                    visualStates[0].Mp3Equip == 2 &&
                    visualStates[0].ActiveItems.Contains(389u) &&
                    committedStates.Count == 1 &&
                    committedStates[0].Resolution.Selector == 161 &&
                    itemVisualStates.Count == 1 &&
                    itemVisualStates[0].ActiveItems.Contains(389u) &&
                    itemVisualStates[0].ActiveItems.Contains(7u),
                    "Rinko MP3=2 did not expose the original item 389 accessory.");
                visualStates.Clear();
                committedStates.Clear();
                itemVisualStates.Clear();
                controller.SetMp3Equip(0, 1);
                Require(
                    visualStates.Count == 1 &&
                    visualStates[0].Resolution.Selector == 165 &&
                    committedStates.Count == 1 &&
                    committedStates[0].Resolution.Selector == 165 &&
                    !committedStates[0].ActiveItems.Contains(389u) &&
                    itemVisualStates.Count == 1 &&
                    !itemVisualStates[0].ActiveItems.Contains(389u),
                    "Rinko MP3=0 did not remove the item 389 accessory.");

                controller.ResetCharacter(0);
                controller.SetCloth(131, 0, 0);
                Require(
                    controller.CaptureState(0).ClothSlots.SequenceEqual(
                        new uint?[] { 77, null, 678, 131 }),
                    "slot-3 fashionSetCloth did not install the original " +
                    "Manaka body fallback and its linked leg.");
                controller.SetCloth(83, 0, 0);
                controller.Commit(0);
                committedStates.Clear();
                controller.SetCoatEquip(2, 0);
                Require(
                    committedStates.Single().ClothResolutions
                        .Select(value => value.Selector)
                        .SequenceEqual(new uint[] { 83, 660 }),
                    "A body with signed field_05=-1 did not clear the prior coat slot.");
                committedStates.Clear();
                controller.SetCoatEquip(1, 0);
                Require(
                    committedStates.Single().ClothResolutions
                        .Select(value => value.Selector)
                        .SequenceEqual(new uint[] { 83, 660 }),
                    "fashionSetCoatEquip(1) did not clear descriptor slot 3.");

                Require(
                    document.TryResolveOuterUnequippedCloth(
                        0, 503, 0, out var manakaOuterBase) &&
                    manakaOuterBase.Selector == 502 &&
                    manakaOuterBase.Variant == 0,
                    "The original outer-equipment base-style lookup was not recovered.");
                controller.ResetCharacter(0);
                controller.SetOuterEquip(0, 0);
                controller.SetCloth(503, 0, 0);
                controller.Commit(0);
                Require(
                    committedStates.Last().Resolution.Selector == 502,
                    "fashionSetOuterEquip(0) did not normalize the outer style.");
                committedStates.Clear();
                controller.SetOuterEquip(1, 0);
                Require(
                    committedStates.Single().Resolution.Selector == 503,
                    "fashionSetOuterEquip(1) did not retain the outer style.");
                visualStates.Clear();
                committedStates.Clear();
                controller.SetLockMode(7, 0);
                controller.SetCoatEquip(3, 0);
                controller.SetOuterEquip(1, 0);
                controller.InitializePresentBox(true, 0, 17);
                controller.SetPresentBoxVisible(false, 0);
                controller.Coordinate(19, 0);
                var lockedState = controller.CaptureState(0);
                Require(
                    lockedState.Locked &&
                    lockedState.LockMode == 7 &&
                    lockedState.CoordinateContext == 0 &&
                    lockedState.CoatEquip == 3 &&
                    lockedState.OuterEquip == 1 &&
                    lockedState.PresentBoxInitialized &&
                    !lockedState.PresentBoxVisible,
                    "fashion lock/equipment/present-box state was not preserved " +
                    "or a locked coordinate was applied.");
                controller.ResetCharacter(0);
                var resetState = controller.CaptureState(0);
                Require(
                    !resetState.Locked &&
                    resetState.CoordinateContext == 0 &&
                    resetState.CoatEquip == 0 &&
                    resetState.OuterEquip == 1 &&
                    resetState.Mp3Equip == 1 &&
                    !resetState.PresentBoxInitialized &&
                    !resetState.PresentBoxVisible &&
                    !resetState.HasCloth &&
                    !resetState.HasCommittedFashion &&
                    !resetState.HasPendingFashion &&
                    resetState.ActiveItems.Count == 0,
                    "ResetCharacter retained stale Fashion equipment or outfit state.");
                visualRequests.Clear();
                visualStates.Clear();
                committedStates.Clear();
                controller.Coordinate(19, 0);
                controller.Commit(0);
                Require(
                    visualRequests.Count == 1 &&
                    visualRequests[0].Selector == 106 &&
                    committedStates.Count == 1 &&
                    committedStates[0].StoryGirlAxis == 0 &&
                    committedStates[0].Resolution.Selector == 106 &&
                    committedStates[0].CoordinateContext == 19,
                    "t000/object0 coordinate 19 did not commit the original " +
                    "Manaka normal-branch selector 106.");

                controller.ResetCharacter(0);
                controller.Coordinate(5, 0);
                Require(
                    controller.CaptureState(0).ClothSlots[0] == 105,
                    "coordinate context 5 did not apply Manaka selector 105.");
                controller.ResetCharacter(1);
                controller.Coordinate(20, 1);
                var rinkoContext20 = controller.CaptureState(1);
                Require(
                    rinkoContext20.ClothSlots[0] == 587 &&
                    rinkoContext20.ClothSlots[1] == 594,
                    "coordinate context 20 did not preserve Rinko's two " +
                    "original composition slots.");
                controller.ResetCharacter(2);
                controller.Coordinate(25, 2);
                Require(
                    controller.CaptureState(2).ClothSlots.SequenceEqual(
                        new uint?[] { 1018, 1019, 1020, 1017 }),
                    "coordinate context 25 did not preserve Nene's fixed " +
                    "four-slot composition.");

                controller.ResetCharacter(0);
                controller.Coordinate(19, 0);
                var raw = controller.CaptureFashionFeedbackRaw(0);
                var beforeInvalid = raw.Descriptor;
                controller.SetCloth(0x1fffe, 0, 0);
                Require(raw.Context == 19 && raw.Descriptor.Cloth.SequenceEqual(beforeInvalid.Cloth),
                    "Native36 invalid signed selector changed raw Fashion context or slots.");
                controller.SetCloth(0x1ffff, 511, 0);
                Require(raw.Context == 0 && raw.Descriptor.Cloth[0] == beforeInvalid.Cloth[0] &&
                    raw.Descriptor.Cloth[2] == -1 && raw.Descriptor.Variants[2] == 255,
                    "Native36 -1 must clear only the shoe slot and retain its low variant byte.");
                Require(!document.TryResolveCloth(0, 83, 255, out _), "Raw-only Native36 fixture became a portable model.");
                controller.SetCloth(0x10053, 511, 0);
                Require(raw.Descriptor.Cloth[0] == 83 && raw.Descriptor.Variants[0] == 255,
                    "Native36 lost the raw selector and variant when no exact portable model exists.");

                var actualStyle = new LovePlusLoverAppearanceState { hair_210 = 2, clothing_seen_298 = new uint[4] };
                var scenarioFashion = LovePlusFashionCoordinateEnvironment.PortableDefault();
                scenarioFashion.AcquireDramaHairAppearance = girl => girl == 0 ? actualStyle : null;
                controller.SetCoordinateEnvironment(scenarioFashion);
                controller.ResetCharacter(0);
                var initialHair = controller.CaptureCoordinateAppearance(0);
                controller.SetCloth(108, 0, 0);
                var wardrobeHair = controller.CaptureCoordinateAppearance(0);
                Require(wardrobeHair.Hair == 5 && wardrobeHair.HairVariant == initialHair.HairVariant &&
                    wardrobeHair.Color.SequenceEqual(initialHair.Color),
                    "Native36 garment-specific hairstyle must preserve the original hair family and other raw fields.");
                controller.SetCloth(108, 255, 0);
                Require(actualStyle.clothing_seen_298.SequenceEqual(new uint[] { 1, 0, 0, 0 }),
                    "Native36 must record the real Style's exact selector and palette bit.");
                actualStyle.clothing_seen_298 = null;
                controller.SetCloth(108, 0, 0);
                Require(actualStyle.clothing_seen_298 == null && controller.CaptureCoordinateAppearance(0).Hair == 5,
                    "Native36 must allow display without inventing an unknown legacy clothing history.");
                controller.SetCoordinateEnvironment(LovePlusFashionCoordinateEnvironment.PortableDefault());

                itemVisualStates.Clear();
                controller.ResetCharacter(0);
                controller.InitializePresentBox(true, 0, 16);
                var preparedPresent = controller.CaptureState(0);
                Require(preparedPresent.PresentBoxInitialized && !preparedPresent.PresentBoxVisible &&
                    preparedPresent.ActiveItems.Contains(2u) && itemVisualStates.Count == 0,
                    "fashionInitPresentBox must only prepare the even-day selector for this Fashion owner.");
                controller.SetPresentBoxVisible(true, 2);
                Require(!controller.CaptureState(0).PresentBoxVisible && itemVisualStates.Count == 0,
                    "fashionSetPresentBoxVisible started a future model or a Fashion refresh without a Studio box.");
                controller.Commit(0);
                Require(itemVisualStates.Single().PresentBoxSelector == 2 &&
                    itemVisualStates.Single().ActiveItems.Contains(2u),
                    "on did not request the prepared box independently of model visibility.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fashionObject);
            }

            var sink = new RecordingFashionSink();
            var commands = LovePlusNativeCommands.CreateDefault(null, null, null, null, sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState()
            };
            runtime.BindScriptClock(new DateTime(2012, 4, 17, 23, 59, 59));
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(36, "fashionSetCloth", Constant(999), Constant(1), Constant(83), Constant(0)),
                            NativeCall(37, "fashionAddItem", Constant(222), Constant(0)),
                            NativeCall(38, "fashionRemoveItem", Constant(222), Constant(0)),
                            NativeCall(40, "fashionSetHairType", Constant(999), Constant(4), Constant(5), Constant(0)),
                            NativeCall(41, "fashionSetHairColor",
                                Constant(11), Constant(22), Constant(33), Constant(0)),
                            NativeCall(42, "fashionSetSuntan", Constant(2), Constant(9), Constant(0)),
                            NativeCall(43, "fashionCoordinate", Constant(999), Constant(0x103), Constant(0)),
                            NativeCall(44, "fashionLock", Constant(1), Constant(0)),
                            NativeCall(45, "fashionSetMP3Equip", Constant(2)),
                            NativeCall(46, "fashionSetCoatEquip", Constant(1), Constant(0)),
                            NativeCall(47, "fashionSetOuterEquip", Constant(0), Constant(0)),
                            NativeCall(48, "fashionInitPresentBox", Constant(1), Constant(0)),
                            NativeCall(49, "fashionSetPresentBoxVisible", Constant(0), Constant(0)),
                            NativeCall(39, "fashionClearItem", Constant(0)),
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Completed &&
                    sink.ClothSelector == 83 && sink.ClothVariant == 1 && sink.GirlAxis == 0 &&
                    sink.AddedItem == 222 && sink.RemovedItem == 222 &&
                    sink.ItemsCleared && sink.HairFieldOne == 5 && sink.HairFieldTwo == 4 &&
                    sink.HairColor.SequenceEqual(new uint[] { 33, 22, 11 }) &&
                    sink.SuntanMode == 9 && sink.SuntanStrength == 2 &&
                    sink.CoordinateContext == 3 && sink.Locked && sink.Mp3Equip == 2 &&
                    sink.Mp3GirlAxis == 1 && sink.CoatEquip == 1 && sink.OuterEquip == 0 &&
                    sink.PresentBoxInitialized && sink.PresentBoxDay == 17 && !sink.PresentBoxVisible,
                $"fashion native commands did not preserve verified VM argument order: {runtime.Error}");

            uint Equipment(ScenarioRuntime owner, int native, params uint[] values)
            {
                StoryModeSpotVisitSmokeTest.Execute(owner, native, new JArray(values.Select(value => (long)value)));
                return owner.ReturnValue;
            }
            var absent = new ScenarioRuntime(new ScenarioGameState(), commands);
            Require(Equipment(absent, 43, 2, 0) == 2 && sink.CoordinateContext == 3 &&
                Equipment(runtime, 43, 88, 0x106, 0) == 3 && sink.CoordinateContext == 6 &&
                Equipment(runtime, 43, 7, uint.MaxValue) == 2 && sink.CoordinateContext == 6 &&
                Equipment(absent, 37, 17, 0) == 2 && sink.AddedItem == 222 &&
                Equipment(absent, 45, 1) == 1 && sink.Mp3Equip == 2,
                "Absent ScriptProcess must leave the Fashion owner unchanged.");
            Require(Equipment(runtime, 37, 79, 0x1001e, 2) == 3 && sink.AddedItem == 30 &&
                Equipment(runtime, 37, 0xffff, 2) == 2 && sink.AddedItem == 30 &&
                Equipment(runtime, 38, 79, 0x18000, 2) == 3 && sink.RemovedItem == 0xffff8000u,
                "Fashion attachment movers must consume the actual signed tail argument.");
            Require(Equipment(absent, 48, 1, 0) == 2 && Equipment(absent, 49, 1, 0) == 2 &&
                Equipment(runtime, 48, 1) == 1 && Equipment(runtime, 48, 1, uint.MaxValue) == 2 &&
                Equipment(runtime, 49) == 0 && !sink.PresentBoxVisible && sink.PresentBoxDay == 17,
                "PresentBox commands changed an absent owner or accepted a missing/invalid input.");
            Require(Equipment(runtime, 48, 999, 0, 0) == 3 && sink.PresentBoxDay == 17 &&
                Equipment(runtime, 49, 999, 256, uint.MaxValue) == 3 && sink.PresentBoxVisible,
                "PresentBox commands must use captured day, trailing ABI, and full-width visibility.");
            Require(Equipment(runtime, 45) == 0 && Equipment(runtime, 45, 0, 0x103) == 2 &&
                sink.Mp3Equip == 3 && sink.Mp3GirlAxis == 1 &&
                Equipment(runtime, 46, 99, 0x102, 2) == 3 && sink.CoatEquip == 2 &&
                Equipment(runtime, 46, 1, 0x10002) == 2 && sink.CoatEquip == 2,
                "Fashion equip setters must preserve argc, low bytes and actual girl selection.");
        }

        private static void TestAudioSelectorLayoutAndCommands(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "audio", "unity_audio_v1.json");
            var document = LovePlusAudioDocument.FromJson(File.ReadAllText(path));
            Require(document.entries.Length == 1774 &&
                    document.TryGet(0x01000000, out var stream) &&
                    stream.name == "STRM_BGM_094" &&
                    stream.layers.Length == 1 &&
                    stream.layers[0].assets.Select(value => value.role)
                        .SequenceEqual(new[] { "intro", "loop" }) &&
                    document.TryGet(0x010002C0, out var sequence) &&
                    sequence.name == "BGM_LP2_050" &&
                    sequence.track_count == 4 &&
                    document.TryGet(0x01000355, out var randomFootstep) &&
                    randomFootstep.name == "SAR_SE_F_FOOTSTEP" &&
                    randomFootstep.playback_status ==
                        "portable_random_loop_sample_scheduler" &&
                    randomFootstep.UsesPortableRandomSampleScheduler &&
                    randomFootstep.HasBoundedControlFlowLoopLayer() &&
                    document.entries.Count(entry =>
                        entry.HasBoundedControlFlowLoopLayer()) == 109 &&
                    document.entries.Sum(entry => entry.variants.Length == 0
                        ? 0
                        : entry.variants[0].layers.Count(layer =>
                            entry.CanResampleControlFlowLayer(layer.layer_index))) == 115 &&
                    document.TryGet(0x01000358, out var portableFoot) &&
                    portableFoot.name == "SAR_SE_F_FOOT" &&
                    portableFoot.UsesPortableRandomSampleScheduler &&
                    document.TryGet(0x0100035B, out var materialZero) &&
                    materialZero.bcseq_global_writes.Length == 1 &&
                    materialZero.bcseq_global_writes[0].variable == 16 &&
                    materialZero.bcseq_global_writes[0].value == 0 &&
                    document.TryGet(0x01000360, out var materialInit) &&
                    materialInit.bcseq_global_writes.Length == 2 &&
                    materialInit.bcseq_global_writes[0].variable == 16 &&
                    materialInit.bcseq_global_writes[0].value == 1 &&
                    materialInit.bcseq_global_writes[1].variable == 17 &&
                    materialInit.bcseq_global_writes[1].value == 0,
                "audio selector contract did not preserve the verified stream/sequence rows.");
            Require(
                document.TryGet(0x010001EE, out var p000Music) &&
                p000Music.name == "BGM_004" &&
                p000Music.archive_volume == 69 &&
                p000Music.track_count == 11 &&
                p000Music.layers.Length == 1 &&
                p000Music.layers[0].assets.Select(asset => asset.role)
                    .SequenceEqual(new[] { "intro", "loop" }) &&
                p000Music.layers[0].assets[0].bytes == 267929 &&
                p000Music.layers[0].assets[0].sha256 ==
                    "817780e16293aefe0c70b4b2445361909f9bb9da9a89508a9789e1ba80e7dc96" &&
                p000Music.layers[0].assets[1].bytes == 1298449 &&
                p000Music.layers[0].assets[1].sha256 ==
                    "6cb6afd1da176e6d6891f1584bc7a14855f70e33f23ff63ea943dcc4be605cd5" &&
                document.TryGet(0x010001EF, out var manakaIntroMusic) &&
                manakaIntroMusic.name == "BGM_005" &&
                manakaIntroMusic.track_count == 11 &&
                manakaIntroMusic.layers.Length == 1 &&
                manakaIntroMusic.layers[0].assets[0].bytes == 13694 &&
                manakaIntroMusic.layers[0].assets[0].sha256 ==
                    "4f4f2ae9928c5c6a31f17e8e88a37ae8cbf0aa7134f8413753c4e1d3009c3edc" &&
                manakaIntroMusic.layers[0].assets[1].bytes == 949686 &&
                manakaIntroMusic.layers[0].assets[1].sha256 ==
                    "8e9a2d5b898fa594e655a8e070d1149ed0487a48290ddabf2e2924d64ae92c02" &&
                document.TryGet(0x010001F5, out var rinkoIntroMusic) &&
                rinkoIntroMusic.name == "BGM_012" &&
                rinkoIntroMusic.track_count == 10 &&
                rinkoIntroMusic.layers.Length == 1 &&
                rinkoIntroMusic.layers[0].assets[0].bytes == 143814 &&
                rinkoIntroMusic.layers[0].assets[0].sha256 ==
                    "8163d72228a135de079b6e46b52142335f92e286251bc5fa7876ee8be8e60409" &&
                rinkoIntroMusic.layers[0].assets[1].bytes == 1355788 &&
                rinkoIntroMusic.layers[0].assets[1].sha256 ==
                    "90975449b6ef9084fb0db5c1f7eeafc99ebefaa1086aa5e612b36f50bcda9f0d" &&
                document.TryGet(0x010001FB, out var neneIntroMusic) &&
                neneIntroMusic.name == "BGM_018" &&
                neneIntroMusic.track_count == 11 &&
                neneIntroMusic.layers.Length == 1 &&
                neneIntroMusic.layers[0].assets[0].bytes == 69067 &&
                neneIntroMusic.layers[0].assets[0].sha256 ==
                    "b7cca3d455e15d7890ad1f0f68b814d12b70baacfb675ca5ca26c73a3263eef5" &&
                neneIntroMusic.layers[0].assets[1].bytes == 1509530 &&
                neneIntroMusic.layers[0].assets[1].sha256 ==
                    "0406d9b3233fd0c3ecefd6b824f5421a8ad446060813dc2ef02bb027307cb9a3" &&
                document.TryGet(0x01000316, out var silentDummy) &&
                silentDummy.name == "SAR_DUMMY" &&
                silentDummy.playback_status == "intentional_silence" &&
                document.TryGet(0x010003CE, out var silentRoomEight) &&
                silentRoomEight.name == "SAR_SE_RM_NLPP_008" &&
                silentRoomEight.playback_status == "intentional_silence" &&
                document.TryGet(0x010003CF, out var silentRoomNine) &&
                silentRoomNine.name == "SAR_SE_RM_NLPP_009" &&
                silentRoomNine.playback_status == "intentional_silence" &&
                document.TryGet(0x01000345, out var firstDoor) &&
                firstDoor.name == "SAR_SE_DOOR_HOUSE_1" &&
                firstDoor.archive_volume == 120 &&
                document.TryGet(0x01000346, out var secondDoor) &&
                secondDoor.name == "SAR_SE_DOOR_HOUSE_2" &&
                secondDoor.archive_volume == 120 &&
                UnityScenarioAudioSink.ResolvePlaybackBus(
                    ScenarioAudioBus.BackgroundMusic, p000Music) ==
                    ScenarioAudioBus.BackgroundMusic &&
                UnityScenarioAudioSink.ResolvePlaybackBus(
                    ScenarioAudioBus.SoundEffect, firstDoor) ==
                    ScenarioAudioBus.SoundEffect &&
                UnityScenarioAudioSink.ResolvePlaybackBus(
                    ScenarioAudioBus.SoundEffect, secondDoor) ==
                    ScenarioAudioBus.SoundEffect &&
                document.TryGet(0x01000313, out var seasonalCrossBusMusic) &&
                seasonalCrossBusMusic.name == "BGM_087_copy0" &&
                seasonalCrossBusMusic.archive_volume == 59 &&
                UnityScenarioAudioSink.ResolvePlaybackBus(
                    ScenarioAudioBus.Environment, seasonalCrossBusMusic) ==
                    ScenarioAudioBus.BackgroundMusic &&
                document.TryGet(0x01000355, out var classifiedFootstep) &&
                UnityScenarioAudioSink.ResolvePlaybackBus(
                    ScenarioAudioBus.SoundEffect, classifiedFootstep) ==
                    ScenarioAudioBus.SoundEffect,
                "script/p000 audio identity, visible BGM multitimbral renders, BCSAR gain, " +
                "or archive-owned playback lane changed.");
            Require(!document.TryGet(1000, out _) && !document.TryGet(1001, out _) &&
                    document.dynamic_selectors.Length == 2 &&
                    document.TryResolveDynamic(1001, 0, out var manakaDynamic) &&
                    manakaDynamic.selector == 0x010001F4 && manakaDynamic.name == "BGM_011" &&
                    document.TryResolveDynamic(1000, 2, out var rinkoAlternate) &&
                    rinkoAlternate.selector == 0x0100021C && rinkoAlternate.name == "BGM_037" &&
                    document.TryResolveGirlBgm(0, null, false, out var manakaDefault) &&
                    manakaDefault.selector == 0x010001EF && manakaDefault.name == "BGM_005" &&
                    document.TryResolveGirlBgm(1, 2, true, out var neneStateTwo) &&
                    neneStateTwo.selector == 0x010001F7,
                "verified ARM dynamic girl BGM tables were not preserved by Unity data.");

            var originalCalendar = new DateTime(2026, 7, 18, 12, 0, 0);
            Require(document.spot_bgm.status == LovePlusSpotBgmData.ExactHostBindingStatus &&
                    document.spot_bgm.pair_rows.Length == 668 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            10055, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var normalSpot) &&
                    normalSpot.ResolverSpotId == 33 &&
                    normalSpot.BgmSelector == 0x0100022B && !normalSpot.StopBgm &&
                    normalSpot.AmbienceSelector == 0x010003DF &&
                    !normalSpot.StopAmbience,
                "sdBgmSpot did not normalize a generated background through BGParam.");
            var p011Calendar = new LovePlusOriginalCalendarDate(
                2026,
                9,
                15,
                LovePlusOriginalCalendarDateSeed.Id + ":20260915");
            var p011Context = LovePlusFriendModeAudioContext.CreateCurrentSpotContext(
                document,
                10722,
                p011Calendar,
                LovePlusFriendModeHomeSlot.Slot0,
                contextMode: 0);
            Require(
                p011Context.OriginalCalendar == new DateTime(2026, 9, 15, 8, 0, 0) &&
                p011Context.SpotSchedule.CurrentSpotRoot == 142 &&
                document.TryResolveSpotBgm(p011Context, out var p011Spot) &&
                p011Spot.ResolverSpotId == 142 &&
                p011Spot.BgmSelector == 0x0100021Du &&
                p011Spot.AmbienceSelector == 0x010003FCu,
                "p011 schedule settlement did not bind its resolved classroom background " +
                "to the original spot BGM and ambience pair.");
            Require(
                document.TryCreateCurrentSpotScheduleContext(10014, out var rootedSpot) &&
                rootedSpot.CurrentSpotRoot == 15,
                "sdBgmSpot current-background host binding lost the recovered SpotParam root.");
            var spotSinkObject = new GameObject("sdBgmSpot host binding smoke");
            try
            {
                var spotSink = spotSinkObject.AddComponent<UnityScenarioAudioSink>();
                spotSink.Initialize(document, null);
                spotSink.ConfigureSpotBgmContextProvider(() => p011Context);
                Require(
                    spotSink.TryResolveConfiguredSpotBgm(
                        out var configuredP011Spot, out var configuredSpotReason) &&
                    configuredSpotReason == null &&
                    configuredP011Spot.BgmSelector == 0x0100021Du &&
                    configuredP011Spot.AmbienceSelector == 0x010003FCu,
                    "Unity sdBgmSpot sink did not consume the bound p011 host context.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(spotSinkObject);
            }
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            133, new DateTime(2026, 11, 15, 12, 0, 0), 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var modeOverride) &&
                    modeOverride.BgmSelector == 0x0100022F &&
                    modeOverride.AmbienceSelector == 0x010003F9,
                "sdBgmSpot query-32 calendar rule lost its mode override.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            133, new DateTime(2026, 9, 27, 12, 0, 0), 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var query47Override) &&
                    query47Override.BgmSelector == 0x01000230,
                "sdBgmSpot query-47 calendar rule lost its mode override.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            11078, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var specialAlias) &&
                    specialAlias.ResolverSpotId == 467 && specialAlias.StopBgm &&
                    specialAlias.AmbienceSelector == 0x01000403,
                "sdBgmSpot special-background alias did not preserve stop/play behavior.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            36, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 3), 0, 2),
                        out var relationshipBgm) &&
                    relationshipBgm.BgmSelector == 0x010001F1,
                "sdBgmSpot girl opcode did not use original mode-zero relationship state.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            5000, new DateTime(2026, 7, 18, 6, 0, 0),
                            0, new LovePlusSpotScheduleContext(999, 3)),
                        out var timeBandBgm) &&
                    timeBandBgm.BgmSelector == 0x01000266 &&
                    timeBandBgm.AmbienceSelector == 0x010003F1,
                "sdBgmSpot generic time-band opcode did not match the ARM table.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            118, new DateTime(2026, 7, 10, 12, 0, 0), 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var beforeSummerRange) &&
                    beforeSummerRange.BgmSelector == 0x01000226 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            118, new DateTime(2026, 7, 11, 12, 0, 0), 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var summerRangeStart) &&
                    summerRangeStart.BgmSelector == 0x01000225 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            118, new DateTime(2026, 9, 1, 12, 0, 0), 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var summerRangeEnd) &&
                    summerRangeEnd.BgmSelector == 0x01000226,
                "sdBgmSpot query-129 second-Saturday-to-September range differs.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            16, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(15, 3)),
                        out var sameScheduleRoot) &&
                    sameScheduleRoot.SpotScheduleState == 0 &&
                    sameScheduleRoot.AmbienceSelector == 0x01000426 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            16, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var differentScheduleRoot) &&
                    differentScheduleRoot.SpotScheduleState == 4 &&
                    differentScheduleRoot.AmbienceSelector == 0x01000400 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            16, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 2)),
                        out var lowerCategorySchedule) &&
                    lowerCategorySchedule.SpotScheduleState == 3,
                "sdBgmSpot did not reproduce the ordinary-root state transform.");
            Require(document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            301, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(999, 3)),
                        out var noMoodRow) &&
                    noMoodRow.SpotScheduleState == 2 &&
                    noMoodRow.AmbienceSelector == 0x01000404 &&
                    document.TryResolveSpotBgm(
                        new LovePlusSpotBgmContext(
                            301, originalCalendar, 0,
                            new LovePlusSpotScheduleContext(301, 3)),
                        out var sameRootOverride) &&
                    sameRootOverride.SpotScheduleState == 0 &&
                    sameRootOverride.AmbienceSelector == 0x01000406,
                "sdBgmSpot did not preserve no-row and same-root schedule states.");
            Require(!MatchesSpotToday(document, 115, new DateTime(2026, 3, 21)) &&
                    MatchesSpotToday(document, 115, new DateTime(2026, 3, 22)) &&
                    MatchesSpotToday(document, 115, new DateTime(2026, 4, 6)) &&
                    !MatchesSpotToday(document, 115, new DateTime(2026, 4, 7)) &&
                    MatchesSpotToday(document, 117, new DateTime(2026, 4, 29)) &&
                    MatchesSpotToday(document, 117, new DateTime(2026, 5, 6)) &&
                    !MatchesSpotToday(document, 117, new DateTime(2026, 5, 7)) &&
                    MatchesSpotToday(document, 117, new DateTime(2027, 5, 5)) &&
                    !MatchesSpotToday(document, 117, new DateTime(2027, 5, 6)),
                "sdBgmSpot spring and Golden Week extended Today ranges differ.");
            Require(!MatchesSpotToday(document, 121, new DateTime(2026, 7, 25)) &&
                    MatchesSpotToday(document, 121, new DateTime(2026, 7, 26)) &&
                    MatchesSpotToday(document, 121, new DateTime(2026, 8, 31)) &&
                    !MatchesSpotToday(document, 121, new DateTime(2026, 9, 1)) &&
                    MatchesSpotToday(document, 127, new DateTime(2026, 12, 22)) &&
                    MatchesSpotToday(document, 127, new DateTime(2027, 1, 6)) &&
                    !MatchesSpotToday(document, 127, new DateTime(2027, 1, 7)) &&
                    MatchesSpotToday(document, 128, new DateTime(2026, 12, 19)) &&
                    MatchesSpotToday(document, 128, new DateTime(2026, 12, 25)) &&
                    !MatchesSpotToday(document, 128, new DateTime(2026, 12, 26)),
                "sdBgmSpot summer and winter extended Today ranges differ.");

            var sink = new RecordingAudioSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                null, null, null, null, null, sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(23, "sdBgmGirl", Constant(6000), Constant(1)),
                            NativeCall(24, "sdBgmSpot"),
                            NativeCall(9, "sdBgmCall", Constant(6000), Constant(0x010002C0)),
                            NativeCall(10, "sdSeCall", Constant(67), Constant(0), Constant(0x010003C1)),
                            NativeCall(11, "sdEnvCall", Constant(4000), Constant(0x010003DF)),
                            NativeCall(15, "sdBgmSetVol", Constant(2000), Constant(70)),
                            NativeCall(16, "sdSeSetVol", Constant(333), Constant(50), Constant(0x010003C1)),
                            NativeCall(17, "sdEnvSetVol", Constant(4000), Constant(60)),
                            NativeCall(18, "sdFootStepsStart", Constant(0)),
                            NativeCall(19, "sdFootStepsEnd", Constant(500)),
                            NativeCall(25, "setLipSync", Constant(0)),
                            NativeCall(20, "sdWaitVoice"),
                            NativeCall(21, "sdWaitSe"),
                            NativeCall(12, "sdBgmStop", Constant(8000)),
                            NativeCall(13, "sdSeStop", Constant(1000), Constant(0x010003C1)),
                            NativeCall(14, "sdEnvStop", Constant(6000)),
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Suspended &&
                    runtime.PendingTicket.Kind == ScenarioTicketKind.Audio &&
                    runtime.PendingTicket.Payload == (uint)ScenarioAudioWaitKind.Voice,
                "sdWaitVoice did not suspend on an audio ticket.");
            status = runtime.Resume(runtime.PendingTicket);
            Require(status == ScenarioRuntimeStatus.Suspended &&
                    runtime.PendingTicket.Payload == (uint)ScenarioAudioWaitKind.SoundEffect,
                "sdWaitSe did not suspend on a sound-effect audio ticket.");
            status = runtime.Resume(runtime.PendingTicket);
            Require(status == ScenarioRuntimeStatus.Completed &&
                    sink.Plays.Count == 3 &&
                    sink.Plays[0].Bus == ScenarioAudioBus.BackgroundMusic &&
                    sink.Plays[0].Selector == 0x010002C0 &&
                    sink.Plays[0].Arguments.SequenceEqual(new uint[] { 6000, 0x010002C0 }) &&
                    sink.Plays[1].Bus == ScenarioAudioBus.SoundEffect &&
                    sink.Plays[2].Bus == ScenarioAudioBus.Environment &&
                    sink.Stops.Count == 3 && sink.Volumes.Count == 3 &&
                    sink.GirlArguments.SequenceEqual(new uint[] { 6000, 1 }) &&
                    sink.Spot && sink.LipSync &&
                    sink.FootstepStarts.Single().SequenceEqual(new uint[] { 0 }) &&
                    sink.FootstepStops.Single().SequenceEqual(new uint[] { 500 }),
                $"audio native commands lost VM argument order or bus identity: " +
                $"status={status}, plays={sink.Plays.Count}, stops={sink.Stops.Count}, " +
                $"volumes={sink.Volumes.Count}, girl=[{string.Join(",", sink.GirlArguments)}], " +
                $"spot={sink.Spot}, lip={sink.LipSync}, " +
                $"footStart={sink.FootstepStarts.Count}, footStop={sink.FootstepStops.Count}, " +
                $"error={runtime.Error}");

            var audioObject = new GameObject("portable-audio-boundary-smoke");
            try
            {
                var portableSink = audioObject.AddComponent<UnityScenarioAudioSink>();
                var footstepStops = 0;
                portableSink.Initialize(document, null);
                portableSink.FootstepsChanged += (active, _) =>
                {
                    if (!active)
                    {
                        footstepStops++;
                    }
                };
                portableSink.StartFootsteps(new uint[] { 0 });
                portableSink.ResetAtPortableBoundary();
                Require(!portableSink.FootstepsActive && footstepStops == 1,
                    "portable event boundary did not stop inherited footstep state.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(audioObject);
            }
        }

        private static void TestRandomAudioRuntimeContract(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "audio", "random_audio_runtime_contract_v1.json");
            var document = LovePlusRandomAudioRuntimeDocument.FromJson(File.ReadAllText(path));
            Require(document.TryGet(
                    0x01000355, out var row, out var sequence, out var soundfont) &&
                    row.name == "SAR_SE_F_FOOTSTEP" &&
                    row.bcseq_entry_offset == 120 &&
                    sequence.commands.Length == 954 &&
                    sequence.commands.Single(command => command.offset == 120).extended &&
                    soundfont.sample_data_offset == 126 &&
                    soundfont.sample_frame_count == 24292 &&
                    soundfont.bindings.Length == 496 &&
                    soundfont.bindings[0].samples[0].sample_name == "0",
                "random BCSEQ/SoundFont runtime recipe differs from the verified corpus.");
        }

        private static void TestRandomBcseqInterpreter(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "audio", "random_audio_runtime_contract_v1.json");
            var document = LovePlusRandomAudioRuntimeDocument.FromJson(File.ReadAllText(path));
            var executions = new List<LovePlusBcseqExecution>();
            var loopingNoteFinishWaitTracks = 0;
            foreach (var source in document.rows)
            {
                Require(document.TryGet(
                        source.Selector, out var row, out var sequence, out var soundfont) &&
                        ReferenceEquals(source, row),
                    "random BCSEQ row did not resolve through its selector index.");
                var execution = LovePlusBcseqInterpreter.Execute(
                    sequence,
                    row.bcseq_entry_offset,
                    row.Selector,
                    null,
                    NaturalNoteWaitResolver(soundfont),
                    row.initial_soundfont_encoded_program);
                Require(ExecutionMatchesTrace(execution, row.portable_trace),
                    $"random BCSEQ portable trace differs for {row.name}.");
                Require((execution.Continuation != null) == row.may_have_control_flow_loop,
                    $"random BCSEQ continuation availability differs for {row.name}.");
                if (execution.Continuation != null)
                {
                    var resumed = LovePlusBcseqInterpreter.Execute(
                        sequence,
                        row.bcseq_entry_offset,
                        row.Selector,
                        null,
                        NaturalNoteWaitResolver(soundfont),
                        row.initial_soundfont_encoded_program,
                        1,
                        execution.Continuation);
                    Require(ExecutionMatchesTrace(resumed, row.portable_resume_trace),
                        $"random BCSEQ resumed trace differs for {row.name}.");
                }
                var continuation = LovePlusBcseqInterpreter.Execute(
                    sequence,
                    row.bcseq_entry_offset,
                    row.Selector,
                    null,
                    NaturalNoteWaitResolver(soundfont),
                    row.initial_soundfont_encoded_program,
                    2);
                Require(ExecutionMatchesTrace(
                        continuation, row.portable_continuation_trace),
                    $"random BCSEQ continuation trace differs for {row.name}.");
                loopingNoteFinishWaitTracks += execution.Tracks.Count(value =>
                    value.TerminatedBy == "looping_note_finish_wait");
                executions.Add(execution);
            }
            Require(loopingNoteFinishWaitTracks == 120,
                "portable BCSEQ interpreter lost looping NoteFinishWait terminals.");
            var footstep = executions[0];
            Require(footstep.RandomValueCount == 3 &&
                    footstep.Events.Count(value => value.Kind == "note") == 1 &&
                    footstep.Events.First(value => value.Kind == "program").Values[0] == 1 &&
                    footstep.Tracks.Length == 1 &&
                    footstep.Tracks[0].LoopStartTick == 0 &&
                    footstep.Tracks[0].LoopEndTick == 65 &&
                    footstep.Tracks[0].LoopStartTick.HasValue &&
                    footstep.Tracks[0].LoopEndTick > footstep.Tracks[0].LoopStartTick,
                "portable BCSEQ interpreter lost CTR's default note-wait timing.");
            Require(document.TryGet(
                    0x01000355,
                    out var footstepRow,
                    out var footstepSequence,
                    out var footstepSoundfont) &&
                    ReferenceEquals(footstepRow, document.rows[0]),
                "portable footstep state fixture did not resolve.");
            var repeatedFootstep = LovePlusBcseqInterpreter.Execute(
                footstepSequence,
                footstepRow.bcseq_entry_offset,
                footstepRow.Selector,
                null,
                NaturalNoteWaitResolver(footstepSoundfont),
                footstepRow.initial_soundfont_encoded_program,
                2);
            Require(repeatedFootstep.RandomValueCount == 6 &&
                    repeatedFootstep.Events.Count(value => value.Kind == "note") == 2 &&
                    repeatedFootstep.Events.Where(value => value.Kind == "note")
                        .Select(value => value.Tick).SequenceEqual(new[] { 0, 65 }) &&
                    repeatedFootstep.Tracks[0].LoopStartTick == 0 &&
                    repeatedFootstep.Tracks[0].LoopEndTick > 65,
                "portable BCSEQ control-loop continuation replayed intro or lost RNG state.");
            var globalState = new LovePlusBcseqGlobalState();
            globalState.SetOriginalVariable(16, 0);
            var materialZero = LovePlusBcseqInterpreter.Execute(
                footstepSequence,
                footstepRow.bcseq_entry_offset,
                footstepRow.Selector,
                globalState,
                NaturalNoteWaitResolver(footstepSoundfont),
                footstepRow.initial_soundfont_encoded_program);
            Require(materialZero.Events.First(value => value.Kind == "program").Values[0] == 0,
                "portable BCSEQ interpreter did not preserve Nintendo global variables.");
        }

        private static void TestRandomSoundFontPcm(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "audio", "random_audio_runtime_contract_v1.json");
            var document = LovePlusRandomAudioRuntimeDocument.FromJson(File.ReadAllText(path));
            Require(document.TryGet(
                    0x01000358, out var row, out var sequence, out var soundfont) &&
                    !row.may_have_control_flow_loop,
                "loop-free portable sample fixture did not resolve.");
            var bytes = File.ReadAllBytes(Path.Combine(repository, soundfont.source));
            using (var pcm = new LovePlusSoundFontPcm(soundfont, bytes))
            {
                var execution = LovePlusBcseqInterpreter.Execute(
                    sequence,
                    row.bcseq_entry_offset,
                    row.portable_pcg32_seed,
                    null,
                    NaturalNoteWaitResolver(soundfont),
                    row.initial_soundfont_encoded_program);
                var note = execution.Events.Single(value => value.Kind == "note");
                var binding = soundfont.bindings.Single(value =>
                    value.encoded_program == row.initial_soundfont_encoded_program &&
                    value.key == note.Values[0] && value.velocity == note.Values[1]);
                var clip = pcm.GetFullClip(binding.samples[0]);
                var samples = new float[clip.samples];
                Require(clip.frequency == binding.samples[0].sample_rate &&
                        clip.GetData(samples, 0) && samples.Any(value => Math.Abs(value) > 0.0001f),
                    "hash-locked SoundFont PCM did not create a non-silent Unity clip.");
            }
        }

        private static Func<int, int, int, LovePlusBcseqNaturalNoteWait>
            NaturalNoteWaitResolver(LovePlusRandomSoundFontData soundfont)
        {
            var bindings = soundfont.bindings.ToDictionary(
                binding => (
                    binding.encoded_program,
                    binding.key,
                    binding.velocity));
            return (program, key, velocity) =>
            {
                if (!bindings.TryGetValue((program, key, velocity), out var binding))
                {
                    throw new FormatException(
                        $"No SoundFont natural-note zone for {program}/{key}/{velocity}.");
                }
                return new LovePlusBcseqNaturalNoteWait
                {
                    DurationSeconds = binding.samples.Max(
                        sample => sample.duration_seconds),
                    Loops = binding.samples.Any(sample => sample.loops),
                };
            };
        }

        private static void TestMobileSafeArea()
        {
            LovePlus.Demo.LovePlusSafeArea.CalculateAnchors(
                new Rect(0f, 80f, 1080f, 2200f),
                1080,
                2400,
                out var minimum,
                out var maximum);
            Require(
                Mathf.Approximately(minimum.x, 0f) &&
                Mathf.Approximately(minimum.y, 80f / 2400f) &&
                Mathf.Approximately(maximum.x, 1f) &&
                Mathf.Approximately(maximum.y, 2280f / 2400f),
                "Android safe-area pixel rectangle was not normalized to canvas anchors.");

            LovePlus.Demo.LovePlusSafeArea.CalculateAnchors(
                new Rect(0f, 0f, 0f, 0f),
                0,
                0,
                out minimum,
                out maximum);
            Require(minimum == Vector2.zero && maximum == Vector2.one,
                "invalid display dimensions did not fall back to the full canvas.");

            var viewportWithHud = LovePlus.Demo.LovePlusDemoBootstrap
                .ResolveScenarioContentViewport(1080, 2400, true);
            var viewportWithoutHud = LovePlus.Demo.LovePlusDemoBootstrap
                .ResolveScenarioContentViewport(1080, 2400, false);
            var fullViewport = new Rect(0f, 0f, 1f, 1f);
            Require(viewportWithHud == fullViewport && viewportWithoutHud == fullViewport,
                "scenario content viewport changed when the overlay HUD was shown or hidden.");
        }

        private static void TestDialogueTextScrolling()
        {
            var canvasObject = new GameObject(
                "Dialogue Text Scroll Test Canvas",
                typeof(Canvas));
            var viewportObject = new GameObject(
                "Dialogue Line Viewport",
                typeof(RectTransform),
                typeof(RectMask2D),
                typeof(LovePlus.Demo.LovePlusDialogueTextScroller));
            var lineObject = new GameObject(
                "Line",
                typeof(RectTransform),
                typeof(Text));
            try
            {
                viewportObject.transform.SetParent(canvasObject.transform, false);
                var viewport = viewportObject.GetComponent<RectTransform>();
                viewport.sizeDelta = new Vector2(224f, 53f);

                lineObject.transform.SetParent(viewport, false);
                var lineRect = lineObject.GetComponent<RectTransform>();
                lineRect.sizeDelta = viewport.sizeDelta;
                var line = lineObject.GetComponent<Text>();
                line.font = LovePlus.Content.LovePlusResources.Load<Font>(
                    "LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf");
                line.fontSize = 11;
                line.alignment = TextAnchor.UpperLeft;
                line.horizontalOverflow = HorizontalWrapMode.Wrap;
                line.verticalOverflow = VerticalWrapMode.Truncate;

                var scroller = viewportObject.GetComponent<
                    LovePlus.Demo.LovePlusDialogueTextScroller>();
                scroller.Initialize(line, 5f);
                scroller.SetText("第一行\n第二行\n第三行");
                Require(
                    Mathf.Approximately(scroller.TopPadding, 5f) &&
                    line.verticalOverflow == VerticalWrapMode.Overflow &&
                    Mathf.Approximately(scroller.ScrollOffset, 0f) &&
                    Mathf.Approximately(lineRect.rect.height, 48f) &&
                    Mathf.Approximately(lineRect.anchoredPosition.y, -5f),
                    "three dialogue lines were clipped or scrolled before filling the viewport.");

                scroller.SetText("第一行\n第二行\n第三行\n第四行");
                Require(
                    lineRect.rect.height > viewport.rect.height &&
                    scroller.ScrollOffset > 0f &&
                    Mathf.Approximately(
                        lineRect.rect.height - scroller.ScrollOffset,
                        viewport.rect.height - scroller.TopPadding),
                    "dialogue text did not scroll upward when a fourth line appeared.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
        }

        private static void TestTouchCommands()
        {
            var sink = new RecordingTouchSink { Status = 1 };
            var commands = LovePlusNativeCommands.CreateDefault(
                null, null, null, null, null, null, sink);
            var waitRuntime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var waitStatus = waitRuntime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(211, "setDateEventTouchIcon", Constant(2)),
                            NativeCall(212, "waitToTouch", Constant(5000)),
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            }, 0);
            Require(waitStatus == ScenarioRuntimeStatus.Suspended &&
                    waitRuntime.PendingTicket.Kind == ScenarioTicketKind.Touch &&
                    waitRuntime.PendingTicket.Payload == 5000 &&
                    sink.Icon == 0 && sink.Timeout == 5000,
                "touch icon/wait commands did not preserve selector, timeout, and ticket kind.");
            Require(waitRuntime.Resume(waitRuntime.PendingTicket) == ScenarioRuntimeStatus.Completed,
                "touch wait did not resume through the ScenarioRuntime ticket contract.");

            var statusRuntime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = statusRuntime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[] { NativeCall(213, "getStatusToTouch") },
                        state_out = StateOut(OperationResult(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = OperationResult(0)
                        }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Completed && statusRuntime.ReturnValue == 1,
                "getStatusToTouch did not publish the touch sink result.");
        }

        private static void TestScreenCommands()
        {
            Require(
                Mathf.Approximately(
                    UnityScenarioScreenSink.SmoothTransitionProgress(0f), 0f) &&
                Mathf.Abs(
                    UnityScenarioScreenSink.SmoothTransitionProgress(0.25f) -
                    0.1464466f) < 0.0001f &&
                Mathf.Approximately(
                    UnityScenarioScreenSink.SmoothTransitionProgress(0.5f), 0.5f) &&
                Mathf.Approximately(
                    UnityScenarioScreenSink.SmoothTransitionProgress(1f), 1f),
                "fade transitions must ease at both endpoints instead of appearing abruptly.");
            var sink = new RecordingScreenSink();
            var background = new RecordingBackgroundFadeSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                null, null, null, background, null, null, null, sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            NativeCall(1015, "subMenuPushType", Constant(8)),
                            NativeCall(1016, "subMenuPopType"),
                            NativeCall(6, "fadeout", Constant(3), Constant(1333)),
                            NativeCall(7, "fadein", Constant(500)),
                            NativeCall(6, "fadeout"),
                            NativeCall(
                                6, "fadeout",
                                Constant(0xdead), Constant(3), Constant(0)),
                            NativeCall(
                                7, "fadein", Constant(1), Constant(uint.MaxValue)),
                            NativeCall(66, "bgFadeOut", Constant(9), Constant(0)),
                            NativeCall(67, "bgFadeIn"),
                            NativeCall(
                                67, "bgFadeIn",
                                Constant(0xdead), Constant(15), Constant(0)),
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = OperationResult(0)
                        }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == 3 &&
                    sink.Fades.Count == 5 && sink.Fades[0].FadeOut &&
                    sink.Fades[0].Mode == 3 && sink.Fades[0].Duration == 1333 &&
                    !sink.Fades[1].FadeOut &&
                    sink.Fades[1].Mode == 12 && sink.Fades[1].Duration == 500 &&
                    sink.Fades[2].FadeOut &&
                    sink.Fades[2].Mode == 0 && sink.Fades[2].Duration == 500 &&
                    sink.Fades[3].FadeOut &&
                    sink.Fades[3].Mode == 3 && sink.Fades[3].Duration == 1 &&
                    !sink.Fades[4].FadeOut &&
                    sink.Fades[4].Mode == 1 && sink.Fades[4].Duration == 500 &&
                    background.Fades.Count == 3 &&
                    background.Fades[0].FadeOut &&
                    background.Fades[0].Mode == 9 &&
                    background.Fades[0].Duration == 1 &&
                    !background.Fades[1].FadeOut &&
                    background.Fades[1].Mode == 0 &&
                    background.Fades[1].Duration == 500 &&
                    !background.Fades[2].FadeOut &&
                    background.Fades[2].Mode == 0 &&
                    background.Fades[2].Duration == 1 &&
                    sink.Pushed.SequenceEqual(new uint[] { 8 }) && sink.PopCount == 1,
                "fade commands did not preserve the original defaults, signed-duration " +
                "normalization, trailing-argument ABI, or independent background channel.");
            Require(
                commands.GetImplementationStatus(6) ==
                    NativeCommandImplementationStatus.Verified &&
                commands.GetImplementationStatus(7) ==
                    NativeCommandImplementationStatus.Verified &&
                commands.GetImplementationStatus(66) ==
                    NativeCommandImplementationStatus.Verified &&
                commands.GetImplementationStatus(67) ==
                    NativeCommandImplementationStatus.Verified,
                "original fade handlers are not marked verified.");
        }

        private static void TestDialogueVisibilityBoundary()
        {
            var host = new GameObject("Dialogue Visibility Host");
            var dialogue = new GameObject("Dialogue Visibility Root");
            var eventSpriteParent = new GameObject(
                "Event Sprite Visibility Parent",
                typeof(RectTransform));
            try
            {
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(null, dialogue, null, null, null);

                dialogue.SetActive(true);
                sink.HideDialogue();
                Require(
                    !dialogue.activeSelf,
                    "a covered presentation boundary left stale dialogue visible.");

                sink.ShowDialogue(new SceneDialogueLine());
                Require(
                    dialogue.activeSelf,
                    "a new dialogue line did not reveal the dialogue UI.");

                sink.HideDialogue();
                sink.ShowChoiceCandidates(Array.Empty<SceneChoiceCandidate>());
                Require(
                    dialogue.activeSelf,
                    "choice presentation did not reveal the dialogue UI.");

                var eventSprite = host.AddComponent<
                    LovePlusEventSpritePresentationController>();
                eventSprite.Initialize(
                    eventSpriteParent.GetComponent<RectTransform>(),
                    new LovePlusEventSpriteDocument());
                var changingCount = 0;
                eventSprite.EventSpriteChanging += () => changingCount++;
                eventSprite.StartEventSprite(0, 0, true);
                eventSprite.EndEventSprite();
                Require(
                    changingCount == 2,
                    "start/endEventSprite did not publish a dialogue-clearing boundary.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(dialogue);
                UnityEngine.Object.DestroyImmediate(eventSpriteParent);
            }
        }

        private static void TestPortableScreenBoundaryReset()
        {
            var canvasObject = new GameObject("Portable Boundary Test Canvas", typeof(Canvas));
            var sink = canvasObject.AddComponent<UnityScenarioScreenSink>();
            try
            {
                sink.Initialize(canvasObject.GetComponent<Canvas>());
                var coveredCount = 0;
                sink.FadeCovered += () => coveredCount++;
                sink.PushSubMenu(8);
                sink.Fade(true, 1, 1);
                Require(Mathf.Approximately(sink.OverlayAlpha, 1f) &&
                        sink.FadeColor == Color.white &&
                        sink.FadeTargetProfile == 0 &&
                        coveredCount == 1 &&
                        sink.SubMenuDepth == 1,
                    "mode-one original fade-out did not produce the white profile.");

                sink.Fade(false, 12, 1);
                Require(Mathf.Approximately(sink.OverlayAlpha, 0f) &&
                        sink.FadeColor == Color.white &&
                        sink.FadeTargetProfile == 0,
                    "default fade-in mode 12 did not retain the preceding controller state.");
                sink.Fade(true, 10, 1);
                Require(sink.FadeColor == Color.black && sink.FadeTargetProfile == 3,
                    "mode-ten fade-out did not select the black target profile three.");
                sink.Fade(false, 9, 1);
                Require(sink.FadeColor == Color.white && sink.FadeTargetProfile == 3,
                    "mode-nine fade-in did not set white and retain the target profile.");
                sink.Fade(false, 0, 1);
                sink.Fade(true, 9, 1);
                Require(sink.FadeColor == Color.white && sink.FadeTargetProfile == 4,
                    "mode-nine fade-out did not set white and select target profile four.");
                sink.Fade(true, 3, 1);
                Require(sink.FadeColor == Color.white && sink.FadeTargetProfile == 0,
                    "mode-three fade-out did not select the white target profile zero.");

                sink.ResetAtPortableBoundary();
                Require(Mathf.Approximately(sink.OverlayAlpha, 0f) &&
                        sink.FadeColor == Color.black &&
                        sink.FadeTargetProfile == 0 &&
                        !sink.IsFading && sink.SubMenuDepth == 0,
                    "portable event boundary left the original fade overlay or submenu state active.");

                var bgFadePath = "resource/animations/runtime/unity_backgrounds_v1.json";
                if (!File.Exists(bgFadePath))
                    bgFadePath = "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_backgrounds_v1.json";
                var database = LovePlusBackgroundDocument.FromJson(File.ReadAllText(bgFadePath));
                var backgroundObject = new GameObject("Original Background Fade Test");
                try
                {
                    var background =
                        backgroundObject.AddComponent<LovePlusBackgroundPresentationController>();
                    background.Initialize(backgroundObject.AddComponent<Camera>(), database);
                    background.SetBackground(11105, 0);
                    background.FadeBackground(true, 1, 1);
                    Require(background.IsBackgroundFading && background.BackgroundFadeChannel0Variant == 4 &&
                        background.BackgroundFadeChannel1Variant == 4 && background.BackgroundFadeAmount == 0f,
                        "the 1 ms bgFadeOut must enter its transitional state before the next frame");
                    background.AdvanceBackgroundFade(0.001f);
                    Require(
                        background.BackgroundFadeTargetState == 1 &&
                        background.BackgroundFadeColor == Color.white &&
                        Mathf.Approximately(background.BackgroundFadeAmount, 1f),
                        "background mode one did not select both targets and the special color.");
                    background.FadeBackground(false, 9, 1);
                    Require(background.IsBackgroundFading && background.BackgroundFadeAmount == 1f,
                        "the 1 ms bgFadeIn must keep its opaque endpoint until the next frame");
                    background.AdvanceBackgroundFade(0.001f);
                    Require(
                        background.BackgroundFadeTargetState == 1 &&
                        background.BackgroundFadeColor == Color.white &&
                        Mathf.Approximately(background.BackgroundFadeAmount, 0f),
                        "bgFadeIn did not reuse bgFadeOut's saved target state.");
                    background.FadeBackground(true, 4, 1);
                    background.FadeBackground(false, 1, 1);
                    Require(
                        background.BackgroundFadeTargetState == 3 &&
                        Mathf.Approximately(background.BackgroundFadeAmount, 0f),
                        "saved background state three unexpectedly dispatched a fade target.");
                    background.FadeBackground(true, 15, 1);
                    background.AdvanceBackgroundFade(0.001f);
                    Require(
                        background.BackgroundFadeTargetState == 1 &&
                        background.LastBackgroundFadeMode == 0 &&
                        background.BackgroundFadeColor == Color.black &&
                        Mathf.Approximately(background.BackgroundFadeAmount, 1f),
                        "out-of-range background fade mode did not normalize to zero.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(backgroundObject);
                }

                var linearBackgroundObject = new GameObject("Linear Background Fade Test");
                try
                {
                    var background = linearBackgroundObject.AddComponent<LovePlusBackgroundPresentationController>();
                    background.Initialize(linearBackgroundObject.AddComponent<Camera>(), database);
                    background.SetBackground(11105, 0);
                    background.FadeBackground(true, 1, 1000);
                    background.AdvanceBackgroundFade(0.25f);
                    Require(Mathf.Approximately(background.BackgroundFadeAmount, 0.25f),
                        "background fade increments must be linear");
                    background.AdvanceBackgroundFade(0.5f);
                    Require(Mathf.Approximately(background.BackgroundFadeAmount, 0.35f),
                        "a 500 ms gap must apply the original fixed 0.1 amount");
                    background.ConfigureStateBytes(0, 0, 0);
                    background.SetBackground(483, 0);
                    Require(background.Current.Resource.status == "dynamic_special", "the fade scope fixture needs a dynamic room");
                    background.FadeBackground(false, 0, 1);
                    background.AdvanceBackgroundFade(0.25f);
                    Require(Mathf.Approximately(background.BackgroundFadeAmount, 0.6f) &&
                        background.BackgroundFadeChannel0Variant == 4 && background.BackgroundFadeChannel1Variant == 4,
                        "a dynamic room must reject the command without replacing an existing static pane transition");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(linearBackgroundObject);
                }

                var fadeStateObject = new GameObject(
                    "Original Background Fade State Machine Test");
                try
                {
                    var background = fadeStateObject.AddComponent<LovePlusBackgroundPresentationController>();
                    background.Initialize(fadeStateObject.AddComponent<Camera>(), database);
                    background.SetBackground(11105, 0);
                    background.FadeBackground(true, 0, 1000);
                    background.FadeBackground(false, 1, 1000);
                    Require(
                        Mathf.Approximately(background.BackgroundFadeAmount, 1f),
                        "an interrupted original bgFadeIn did not restart from its " +
                        "opaque channel endpoint");

                    background.FadeBackground(true, 0, 1);
                    background.AdvanceBackgroundFade(0.001f);
                    background.FadeBackground(true, 0, 1000);
                    Require(
                        Mathf.Approximately(background.BackgroundFadeAmount, 1f) &&
                        !background.IsBackgroundFading,
                        "a repeated original black bgFadeOut restarted from its " +
                        "terminal state");

                    background.FadeBackground(false, 0, 1);
                    background.AdvanceBackgroundFade(0.001f);
                    background.FadeBackground(true, 8, 1);
                    background.AdvanceBackgroundFade(0.001f);
                    Require(
                        background.BackgroundFadeTargetState == 2 &&
                        background.BackgroundFadeChannel0Variant == 0 &&
                        background.BackgroundFadeChannel1Variant == 2 &&
                        Mathf.Approximately(
                            background.BackgroundFadeChannel0Amount, 0f) &&
                        Mathf.Approximately(
                            background.BackgroundFadeChannel1Amount, 1f),
                        "background mode eight did not select only original fade " +
                        "channel one");

                    background.FadeBackground(false, 0, 1);
                    background.AdvanceBackgroundFade(0.001f);
                    background.FadeBackground(true, 4, 1);
                    Require(
                        background.BackgroundFadeTargetState == 3 &&
                        background.BackgroundFadeChannel0Variant == 0 &&
                        background.BackgroundFadeChannel1Variant == 0,
                        "background target state three unexpectedly dispatched an " +
                        "original fade channel");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(fadeStateObject);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
        }

        private static void TestSceneDataRandomAccessAndBindings(string repository)
        {
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");

            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                Require(reader.Index.scene_count == 1645, "SceneData index count changed unexpectedly.");

                var a035 = reader.ReadScene("lp2:NLP_01:a035");
                var object12 = a035.RequireObject(12);
                var binding = new SceneDataPresentationBinding(object12);
                var sink = new RecordingPresentationSink();
                Require(binding.PresentDialogueForVoice(66456, sink), "voice 66456 did not bind to dialogue.");
                Require(sink.Dialogues.Count == 1, "dialogue binding emitted an unexpected line count.");
                Require(sink.Dialogues[0].Speaker == "姉ヶ崎", "dialogue speaker mismatch.");
                Require(sink.Dialogues[0].Text == "最高……ふふ。", "dialogue text mismatch.");
                Require(sink.Dialogues[0].VoicePath.EndsWith("voice_066456.wav", StringComparison.Ordinal),
                    "dialogue WAV reference mismatch.");

                // A second scene proves that the pack is actually seeking by index rather than
                // relying on the first record, and exercises the conservative choice candidates.
                var a001 = reader.ReadScene("lp2:NLP_01:a001");
                var choiceBinding = new SceneDataPresentationBinding(a001.RequireObject(4));
                choiceBinding.PresentChoiceCandidates(sink);
                Require(sink.Choices.Count > 0, "SceneData choice candidates were not exposed to the UI sink.");
                Require(sink.Choices.All(choice => !string.IsNullOrEmpty(choice.Text)),
                    "SceneData choice candidate has no text.");

                var activeManakaDialogue = reader.ReadScene("lp2:script:t028")
                    .RequireObject(11);
                Require(activeManakaDialogue.TextAt(1) == "话说回来……",
                    "visible Manaka dialogue did not come from the Unicode Chinese patch source.");
            }
        }

        private static void TestRepresentativeScenario(string repository)
        {
            var scenarioPath = Path.Combine(
                repository, "resource", "scripts", "native_commands", "samples",
                "NLP_01_a035_object12.annotated.scenario.json");
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data", "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data", "loveplus_scene_data_v1.pack");

            var document = ScenarioIrDocument.FromJson(File.ReadAllText(scenarioPath));
            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                var sceneObject = reader.ReadScene("lp2:NLP_01:a035").RequireObject(12);
                var binding = new SceneDataPresentationBinding(sceneObject);
                var sink = new RecordingPresentationSink();
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(sink, binding);

                // The fixture selects the timer branch and has no presentation
                // barrier. Individual motion and timer commands still use their
                // actual native wait registrations.
                commands.Register(215, _ => ScenarioCommandResult.Completed(0), replace: true);
                commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);

                var runtime = new ScenarioRuntime(state, commands);
                using (var trace = new ScenarioGoldenTraceRecorder(
                           runtime,
                           "lp2:NLP_01:a035",
                           "unity_runtime_smoke",
                           Application.unityVersion))
                {
                    var status = runtime.Start(document.RequireObject(12), 0);
                    Require(status == ScenarioRuntimeStatus.Suspended &&
                        runtime.PendingTicket.Kind == ScenarioTicketKind.Motion &&
                        runtime.PendingTicket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                        runtime.PendingTicket.Payload == 695,
                        "a035/object12 did not wait for the first model task.");
                    Require(sink.Motions.Contains(695), "pre-wait motion selector was not emitted.");
                    status = runtime.Resume(runtime.PendingTicket);
                    Require(status == ScenarioRuntimeStatus.Suspended, "a035/object12 did not suspend at waitTime.");
                    Require(runtime.PendingTicket.Kind == ScenarioTicketKind.Timer, "waitTime returned the wrong ticket kind.");
                    Require(runtime.PendingTicket.Payload == 67, "waitTime duration mismatch.");

                    status = runtime.Resume(runtime.PendingTicket);
                    Require(status == ScenarioRuntimeStatus.Suspended &&
                        runtime.PendingTicket.Kind == ScenarioTicketKind.Motion &&
                        runtime.PendingTicket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                        runtime.PendingTicket.Payload == 33,
                        "a035/object12 did not wait for the second model task.");
                    status = runtime.Resume(runtime.PendingTicket);
                    Require(status == ScenarioRuntimeStatus.Completed,
                        $"a035/object12 did not complete after resume: {runtime.Error}");
                    Require(runtime.ReturnValue == 0, "representative scene return value mismatch.");
                    Require(state.ReadBitFlag(2164262463) == 1, "setBitFlag side effect was not preserved.");
                    Require(sink.Voices.SequenceEqual(new[] { 66456u }), "representative voice sequence mismatch.");
                    Require(sink.Dialogues.Count == 1 && sink.Dialogues[0].Text == "最高……ふふ。",
                        "voice-to-dialogue presentation binding failed during runtime execution.");
                    Require(sink.Motions.Contains(33) && sink.Faces.Contains(42),
                        "post-wait animation/face commands were not emitted.");

                    ValidateRepresentativeGoldenTrace(trace.Document);
                    var tracePath = Path.Combine(
                        repository, "resource", "scripts", "golden_trace", "unity",
                        "NLP_01_a035_object12.trace.json");
                    Directory.CreateDirectory(Path.GetDirectoryName(tracePath));
                    File.WriteAllText(tracePath, trace.ToJson());
                }
            }
        }

        private static void ValidateRepresentativeGoldenTrace(JObject trace)
        {
            Require((string)trace["schema"] == ScenarioGoldenTraceRecorder.Schema,
                "Golden Trace schema mismatch.");
            var events = (JArray)trace["events"];
            Require(events != null && events.Count == 16,
                $"Golden Trace expected 16 events, got {events?.Count ?? 0}.");
            for (var index = 0; index < events.Count; index++)
            {
                Require((int)events[index]["sequence"] == index,
                    "Golden Trace sequence is not contiguous.");
            }

            var nativeCalls = events
                .Cast<JObject>()
                .Where(value => (string)value["kind"] == "native_call")
                .ToArray();
            Require(nativeCalls.Length == 11, "Golden Trace native call count mismatch.");
            Require(nativeCalls.Select(value => (long)value["function_id"]).SequenceEqual(
                    new long[] { 76, 215, 50, 53, 5, 1, 50, 53, 52, 54, 8 }),
                "Golden Trace native function order mismatch.");
            Require(nativeCalls[4]["result"]?["status"]?.Value<string>() == "suspended" &&
                    nativeCalls[4]["result"]?["ticket"]?["kind"]?.Value<string>() == "timer" &&
                    nativeCalls[4]["result"]?["ticket"]?["payload"]?.Value<uint>() == 67,
                "Golden Trace waitTime ticket mismatch.");

            var resumedTickets = events.Cast<JObject>().Where(value => (string)value["kind"] == "resume")
                .Select(value => (value["ticket"]["kind"].Value<string>(), value["ticket"]["payload"].Value<uint>()));
            Require(resumedTickets.SequenceEqual(new[] { ("motion", 695u), ("timer", 67u), ("motion", 33u) }),
                "Golden Trace motion and timer resume order mismatch.");
            var final = (JObject)trace["final"];
            Require((string)final?["status"] == "completed" && (uint)final["return_value"] == 0,
                "Golden Trace final result mismatch.");
            var deltas = (JArray)final["state_deltas"];
            Require(deltas.Count == 1 && (string)deltas[0]["domain"] == "bit_flag" &&
                    (long)deltas[0]["key"] == 2164262463 && (uint)deltas[0]["after"] == 1,
                "Golden Trace final state delta mismatch.");
        }

        private static void TestExpressionSlotsDispatchAndBackground()
        {
            var sink = new RecordingPresentationSink();
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(sink);
            var runtime = new ScenarioRuntime(state, commands, new ConstantDispatchHandler(9));

            var entryBlock = new ScenarioBasicBlock
            {
                label = "L_0000",
                operations = new[]
                {
                    SlotSnapshot("argument", 0, 1),
                    new ScenarioOperation
                    {
                        op = "slot_write", domain = "global", slot = 0,
                        value = SlotRead("argument", 0, 1)
                    },
                    new ScenarioOperation
                    {
                        op = "slot_write", domain = "local", slot = 2,
                        value = Unary("negate", Constant(1))
                    },
                    SlotSnapshot("local", 2, 4),
                    new ScenarioOperation
                    {
                        op = "call_native", function_id = 55, function = "setBackGround",
                        argument_count = 1, source_offsets = new[] { 10, 12 },
                        arguments = new[]
                        {
                            new ScenarioArgument
                            {
                                value = Binary("add", Unary("bool", SlotRead("local", 2, 4)), Constant(99))
                            }
                        }
                    },
                    new ScenarioOperation
                    {
                        op = "dispatch_id", dispatch_id = 123, source_offsets = new[] { 20 }
                    }
                },
                state_out = new ScenarioBlockState
                {
                    accumulator = OperationResult(20),
                    condition_flag = Binary("equal", OperationResult(20), Constant(9))
                },
                terminator = new ScenarioTerminator
                {
                    op = "jump_if", sense = "true", target = "L_good", fallthrough = "L_bad",
                    condition = Binary("equal", OperationResult(20), Constant(9))
                }
            };
            var goodBlock = new ScenarioBasicBlock
            {
                label = "L_good",
                operations = Array.Empty<ScenarioOperation>(),
                state_out = StateOut(Constant(42)),
                terminator = new ScenarioTerminator { op = "jump", target = "L_return" }
            };
            var returnBlock = new ScenarioBasicBlock
            {
                label = "L_return",
                operations = Array.Empty<ScenarioOperation>(),
                state_out = StateOut(new ScenarioExpression
                {
                    kind = "block_input", name = "accumulator"
                }),
                terminator = new ScenarioTerminator
                {
                    op = "return",
                    value = new ScenarioExpression { kind = "block_input", name = "accumulator" }
                }
            };
            var badBlock = new ScenarioBasicBlock
            {
                label = "L_bad",
                operations = Array.Empty<ScenarioOperation>(),
                state_out = StateOut(Constant(0)),
                terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
            };
            var scenario = new ScenarioObjectIr
            {
                index = 99,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 7, target = "L_0000", code_offset = 0 }
                },
                blocks = new[] { entryBlock, goodBlock, returnBlock, badBlock }
            };

            var status = runtime.Start(scenario, 7, new[] { 7u });
            Require(status == ScenarioRuntimeStatus.Completed, $"synthetic IR failed: {runtime.Error}");
            Require(runtime.ReturnValue == 42, "dispatch result did not drive the expected branch.");
            Require(state.ReadGlobal(0) == 7, "argument/global slot execution failed.");
            Require(sink.Backgrounds.SequenceEqual(new[] { 100u }),
                "local slot/unary/binary expression did not produce background selector 100.");

            var endStream = new ScenarioObjectIr
            {
                index = 100,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_end", code_offset = 0 }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_end",
                        operations = Array.Empty<ScenarioOperation>(),
                        state_out = StateOut(Constant(123)),
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            };
            status = runtime.Start(endStream);
            Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 123,
                "end_stream did not preserve explicit block state_out.");

            var snapshotScenario = new ScenarioObjectIr
            {
                index = 101,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_snapshot", code_offset = 0 }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_snapshot",
                        operations = new[]
                        {
                            SlotSnapshot("local", 0, 30),
                            new ScenarioOperation
                            {
                                op = "slot_write", domain = "local", slot = 0, value = Constant(9)
                            },
                            new ScenarioOperation
                            {
                                op = "call_native", function_id = 55, function = "setBackGround",
                                argument_count = 1, source_offsets = new[] { 40, 42 },
                                arguments = new[]
                                {
                                    new ScenarioArgument { value = SlotRead("local", 0, 30) }
                                }
                            }
                        },
                        state_out = StateOut(OperationResult(40)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            };
            status = runtime.Start(snapshotScenario);
            Require(status == ScenarioRuntimeStatus.Completed && sink.Backgrounds.Last() == 0,
                "slot_snapshot did not preserve a read made before the same slot was overwritten.");
        }

        private static void TestNestedToken64CallAndReturn(bool nativeCall = false, bool dialogueCall = false)
        {
            var callee = new ScenarioObjectIr
            {
                index = 2,
                route = new ScenarioDispatchRoute
                {
                    dispatch_route_high = 0x01020300,
                    dispatch_route_low = 0x04050000
                },
                entry_points = new[]
                {
                    new ScenarioEntryPoint { selector = 7, target = "L_callee" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_callee",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "slot_write", domain = "local", slot = 2,
                                value = Constant(99)
                            }
                        },
                        state_out = StateOut(Constant(37)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return", value = Constant(37)
                        }
                    }
                }
            };
            var caller = new ScenarioObjectIr
            {
                index = 1,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { selector = 0, target = "L_caller" }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_caller",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "slot_write", domain = "local", slot = 2,
                                value = Constant(9)
                            },
                            new ScenarioOperation
                            {
                                op = "dispatch_token64",
                                token_hex = "0x0102030004050007",
                                target_route_high = 0x01020300,
                                target_route_low = 0x04050000,
                                entry_selector = 7,
                                source_offsets = new[] { 20 }
                            },
                            SlotSnapshot("argument", 1, 30),
                            SlotSnapshot("local", 2, 32)
                        },
                        state_out = StateOut(Binary(
                            "add",
                            Binary("add", OperationResult(20), SlotRead("argument", 1, 30)),
                            SlotRead("local", 2, 32))),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = Binary(
                                "add",
                                Binary("add", OperationResult(20), SlotRead("argument", 1, 30)),
                                SlotRead("local", 2, 32))
                        }
                    }
                }
            };

            if (nativeCall)
            {
                var call = caller.blocks[0].operations[1];
                call.op = "call_native";
                call.function_id = 306;
                call.function = "commandTalkGirlScriptCall";
                call.token_hex = null;
                callee.blocks[0].operations = callee.blocks[0].operations.Concat(new[]
                {
                    new ScenarioOperation
                    {
                        op = "call_native", function_id = 65500, function = "test_wait",
                        source_offsets = new[] { 40 }
                    }
                }).ToArray();
            }
            if (dialogueCall)
            {
                var call = caller.blocks[0].operations[1];
                call.op = "call_native"; call.function_id = 65501; call.function = "test_dialogue";
            }
            var catalog = new ScenarioScriptCatalog().Add(callee);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(65501, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue)));
            commands.Register(65500, _ => ScenarioCommandResult.Suspended(
                new ScenarioAsyncTicket(ScenarioTicketKind.Timer)));
            var runtime = new ScenarioRuntime(
                new ScenarioGameState(), commands, scriptResolver: catalog);
            // Test input to native 306; this does NOT pretend to implement 304.
            var selectedToken = 0x0102030004050007ul;
            runtime.ExecutionStarted += (_, __, ___) => runtime.CommandTalkScriptToken = selectedToken;
            var callCount = 0;
            var returnCount = 0;
            runtime.ScriptCallStarted += (_, target) =>
            {
                Require(target == callee && runtime.TokenCallDepth == 1,
                    "Token64 call did not enter the resolved callee frame.");
                callCount++;
            };
            runtime.ScriptCallReturned += (target, value) =>
            {
                Require(target == callee && value == 37 && runtime.TokenCallDepth == 0,
                    "Token64 return did not restore the caller frame and value.");
                returnCount++;
            };

            var status = runtime.Start(caller);
            if (dialogueCall)
            {
                var pending = runtime.PendingTicket;
                Require(status == ScenarioRuntimeStatus.Suspended && runtime.TokenCallDepth == 0, "Dialogue was not suspended.");
                try { runtime.ResumeDialogueWithScriptCall(new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue), selectedToken); throw new Exception("Accepted stale dialogue."); }
                catch (InvalidOperationException) { }
                try { runtime.ResumeDialogueWithScriptCall(pending, 0x01020300ff050007ul); throw new Exception("Accepted missing route."); }
                catch (FormatException) { }
                Require(ReferenceEquals(runtime.PendingTicket, pending) && runtime.TokenCallDepth == 0,
                    "Failed interruption consumed its caller.");
                status = runtime.ResumeDialogueWithScriptCall(pending, selectedToken);
            }
            if (nativeCall)
            {
                Require(status == ScenarioRuntimeStatus.Suspended && runtime.TokenCallDepth == 1,
                    "native306 must enter the selected callee and retain its frame during a wait");
                status = runtime.Resume(runtime.PendingTicket, 0);
            }
            // Native306 returns argc independently of the callee's
            // argument1 result. Direct and dialogue calls keep both copies.
            var expected = nativeCall ? 46u : 83u;
            Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                $"Token64 call/argument[1]/local restoration failed: {runtime.Error}");
            Require(callCount == 1 && returnCount == 1 && runtime.TokenCallDepth == 0,
                "Token64 nested call events or depth were not balanced.");
            if (nativeCall)
            {
                selectedToken = 0;
                status = runtime.Start(caller);
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 9 && callCount == 1,
                    "zero native306 token is a no-op, not a fabricated scene call");
                selectedToken = 0x0102030004050008ul;
                status = runtime.Start(caller);
                Require(status == ScenarioRuntimeStatus.Faulted && runtime.Error is FormatException,
                    "native306 must reject an absent SOB2 entry selector");
                selectedToken = 0x01020300ff050007ul;
                status = runtime.Start(caller);
                Require(status == ScenarioRuntimeStatus.Faulted && runtime.Error is FormatException,
                    "native306 must not silently discard an unresolved nonzero route");
            }
        }

        private static void TestRepeatedSlotSnapshotRefresh()
        {
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(
                state, LovePlusNativeCommands.CreateDefault(null));
            var previousValue = SlotRead("local", 0, 30);
            var incremented = Binary("add", previousValue, Constant(1));
            var loop = new ScenarioBasicBlock
            {
                label = "L_loop",
                operations = new[]
                {
                    SlotSnapshot("local", 0, 30),
                    new ScenarioOperation
                    {
                        op = "slot_write",
                        domain = "local",
                        slot = 0,
                        value = incremented
                    },
                    new ScenarioOperation
                    {
                        op = "slot_write",
                        domain = "global",
                        slot = 0,
                        value = incremented
                    }
                },
                state_out = new ScenarioBlockState
                {
                    accumulator = previousValue,
                    condition_flag = Binary(
                        "less_than_unsigned", previousValue, Constant(1))
                },
                terminator = new ScenarioTerminator
                {
                    op = "jump_if",
                    sense = "true",
                    target = "L_loop",
                    fallthrough = "L_return",
                    condition = Binary(
                        "less_than_unsigned", previousValue, Constant(1))
                }
            };
            var scenario = new ScenarioObjectIr
            {
                index = 102,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_loop",
                        code_offset = 0
                    }
                },
                blocks = new[]
                {
                    loop,
                    new ScenarioBasicBlock
                    {
                        label = "L_return",
                        operations = Array.Empty<ScenarioOperation>(),
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = Constant(0)
                        }
                    }
                }
            };

            var status = runtime.Start(scenario);
            Require(
                status == ScenarioRuntimeStatus.Completed &&
                state.ReadGlobal(0) == 2,
                "a loop did not refresh a repeated slot_snapshot source offset");
        }

        private static void TestDivideByZeroMatchesOriginalVm()
        {
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(
                state, LovePlusNativeCommands.CreateDefault(null));
            var scenario = new ScenarioObjectIr
            {
                index = 103,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_entry",
                        code_offset = 0
                    }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_entry",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "slot_write",
                                domain = "global",
                                slot = 0,
                                value = Binary("divide", Constant(7), Constant(0))
                            }
                        },
                        state_out = StateOut(Constant(0)),
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = Constant(0)
                        }
                    }
                }
            };

            var status = runtime.Start(scenario);
            Require(
                status == ScenarioRuntimeStatus.Completed &&
                state.ReadGlobal(0) == 0,
                "DIVIDE by zero did not match original VM result 0");
        }

        private static void TestOpeningScenarioClosure(string repository)
        {
            var scenarioDirectory = Path.Combine(
                repository, "resource", "scripts", "events", "scenarios");
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");
            var closure = new[]
            {
                (Name: "p000", SceneId: "lp2:script:p000"),
                (Name: "t000", SceneId: "lp2:script:t000"),
                (Name: "k000", SceneId: "lp2:script:k000"),
                (Name: "a000", SceneId: "lp2:script:a000"),
                (Name: "p800", SceneId: "lp2:script:p800"),
                (Name: "p900", SceneId: "lp2:script:p900")
            };

            var documents = closure.ToDictionary(
                value => value.Name,
                value => ScenarioIrDocument.FromJson(File.ReadAllText(Path.Combine(
                    scenarioDirectory,
                    $"script_{value.Name}.annotated.scenario.json"))),
                StringComparer.Ordinal);
            var scripts = new ScenarioScriptCatalog();
            var sceneData = new SceneDataPresentationCatalog();
            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                foreach (var member in closure)
                {
                    var closureDocument = SelectOpeningClosureObjects(
                        member.Name, documents[member.Name]);
                    scripts.Add(closureDocument);
                    sceneData.Add(closureDocument, reader.ReadScene(member.SceneId));
                }
            }
            Require(scripts.Count == 29 && sceneData.Count == 29,
                "script-bank opening closure must contain 15 p000 + 4/4/4 heroine + p800/p900 object0 routes.");

            foreach (var member in closure)
            {
                var document = SelectOpeningClosureObjects(
                    member.Name, documents[member.Name]);
                foreach (var scenarioObject in document.objects)
                {
                    foreach (var operation in scenarioObject.blocks.SelectMany(
                                 block => block.operations ?? Array.Empty<ScenarioOperation>()))
                    {
                        if (operation.op != "dispatch_token64")
                        {
                            continue;
                        }
                        Require(scripts.TryResolve(
                                operation.target_route_high,
                                operation.target_route_low,
                                out _),
                            $"p000 closure has dangling route {operation.token_hex}.");
                    }
                }
            }

            var sink = new RecordingPresentationSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                sink, sceneDataCatalog: sceneData);
            commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
            commands.Register(128, _ => ScenarioCommandResult.Completed(0), replace: true);
            var runtime = new ScenarioRuntime(
                new ScenarioGameState(),
                commands,
                new SceneDataPresentationDispatchHandler(sceneData, sink),
                scripts);

            var status = runtime.Start(documents["p000"].RequireObject(0));
            var resumeCount = 0;
            while (status == ScenarioRuntimeStatus.Suspended &&
                   runtime.PendingTicket.Kind != ScenarioTicketKind.Choice &&
                   resumeCount++ < 100)
            {
                status = runtime.Resume(runtime.PendingTicket);
            }

            Require(status == ScenarioRuntimeStatus.Suspended &&
                    runtime.PendingTicket.Kind == ScenarioTicketKind.Choice &&
                    runtime.PendingTicket.Payload == 3,
                $"p000 did not reach its first three-way room choice: {runtime.Error}");
            Require(runtime.CurrentScenarioObject.index == 5 && runtime.TokenCallDepth == 2,
                "p000 room choice was not reached through object0 -> seasonal object -> object5.");
            Require(sink.Dialogues.Any(line => line.Text == "这里就是十羽野市啊……。"),
                "script/p000 opening dialogue did not come from the Unicode Chinese patch source.");
            Require(sink.Choices.Select(choice => choice.Text).SequenceEqual(new[]
                {
                    "很有学生样的简洁房间",
                    "成熟又时尚的房间",
                    "沉稳雅致的和风房间"
                }),
                "p000 first room choice did not use the three Chinese patch records.");
        }

        private static ScenarioIrDocument SelectOpeningClosureObjects(
            string name,
            ScenarioIrDocument document)
        {
            if (name != "p800" && name != "p900")
            {
                return document;
            }

            return new ScenarioIrDocument
            {
                schema = document.schema,
                source = document.source,
                source_format = document.source_format,
                objects = new[] { document.RequireObject(0) }
            };
        }

        private static void TestScriptP000ResourceSelectors(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "scripts", "events", "scenarios",
                "script_p000.annotated.scenario.json");
            var document = ScenarioIrDocument.FromJson(File.ReadAllText(path));
            var calls = document.objects.SelectMany(scenarioObject =>
                scenarioObject.blocks.SelectMany(block =>
                    block.operations ?? Array.Empty<ScenarioOperation>()))
                .Where(operation => operation.op == "call_native")
                .ToArray();

            Require(calls.Any(operation =>
                        operation.function == "sdBgmCall" &&
                        ConstantArguments(operation).SequenceEqual(new[] { 0x010001EEu })) &&
                    !calls.Any(operation =>
                        operation.function == "sdBgmCall" &&
                        ConstantArguments(operation).Contains(0x010001DBu)),
                "script/p000 must call BGM_004 and must not retain the NLP_01 P016 binding.");
            Require(calls.Any(operation =>
                        operation.function == "sdSeCall" &&
                        ConstantArguments(operation).Contains(0x01000345u)) &&
                    calls.Any(operation =>
                        operation.function == "sdSeCall" &&
                        ConstantArguments(operation).Contains(0x01000346u)) &&
                    !calls.Any(operation =>
                        operation.function == "sdSeCall" &&
                        ConstantArguments(operation).Any(value =>
                            value == 0x010002F3u || value == 0x010002F4u)),
                "script/p000 must use its house-door sound pair instead of NLP_01 BGM selectors.");
            Require(calls.Any(operation =>
                        operation.function == "setBackGround" &&
                        ConstantArguments(operation).Contains(467u)) &&
                    calls.Any(operation =>
                        operation.function == "setBackGround" &&
                        ConstantArguments(operation).Contains(488u)) &&
                    calls.Any(operation =>
                        operation.function == "setBackGround" &&
                        ConstantArguments(operation).Contains(489u)) &&
                    !calls.Any(operation =>
                        operation.function == "setBackGround" &&
                        ConstantArguments(operation).Any(value =>
                            value == 453u || value == 473u || value == 474u)),
                "script/p000 must preserve its own apartment background selectors.");
        }

        private static void TestOpeningScenarioChoicesAndState(string repository)
        {
            var scenarioDirectory = Path.Combine(
                repository, "resource", "scripts", "events", "scenarios");
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");
            var closure = new[]
            {
                (Name: "p000", SceneId: "lp2:script:p000"),
                (Name: "t000", SceneId: "lp2:script:t000"),
                (Name: "k000", SceneId: "lp2:script:k000"),
                (Name: "a000", SceneId: "lp2:script:a000"),
                (Name: "p800", SceneId: "lp2:script:p800"),
                (Name: "p900", SceneId: "lp2:script:p900")
            };
            var documents = closure.ToDictionary(
                value => value.Name,
                value => ScenarioIrDocument.FromJson(File.ReadAllText(Path.Combine(
                    scenarioDirectory,
                    $"script_{value.Name}.annotated.scenario.json"))),
                StringComparer.Ordinal);
            var scripts = new ScenarioScriptCatalog();
            var sceneData = new SceneDataPresentationCatalog();
            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                foreach (var member in closure)
                {
                    var closureDocument = SelectOpeningClosureObjects(
                        member.Name, documents[member.Name]);
                    scripts.Add(closureDocument);
                    sceneData.Add(closureDocument, reader.ReadScene(member.SceneId));
                }
            }

            var heroineNames = new[] { "t000", "k000", "a000" };
            var expectedRoomStyles = new[] { 1, 0, 2 };
            ScenarioGameStateSnapshot manakaOpeningState = null;
            for (var girl = 0; girl < heroineNames.Length; girl++)
            {
                var progression = new LovePlusProgressionState();
                var profile = progression.OpeningProfile;
                var sink = new RecordingPresentationSink();
                var commands = LovePlusNativeCommands.CreateDefault(
                    sink, sceneDataCatalog: sceneData);
                commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
                commands.Register(128, _ => ScenarioCommandResult.Completed(0), replace: true);
                commands.Register(103, context =>
                {
                    profile.SetRoomStyle(context.RequireLastArgument());
                    return ScenarioCommandResult.Completed();
                }, replace: true);
                commands.Register(102, context =>
                {
                    profile.SetFirstPersonStyle(context.RequireLastArgument());
                    return ScenarioCommandResult.Completed();
                }, replace: true);
                commands.Register(292, _ =>
                {
                    profile.SetCharacter(girl);
                    return ScenarioCommandResult.Completed(checked((uint)girl));
                }, replace: true);
                foreach (var functionId in new uint[]
                         {
                             30, 31, 33, 34, 45, 66, 67, 69, 70
                         })
                {
                    commands.Register(functionId, _ => ScenarioCommandResult.Completed(), replace: true);
                }

                var scenarioState = new ScenarioGameState();
                var runtime = new ScenarioRuntime(
                    scenarioState,
                    commands,
                    new SceneDataPresentationDispatchHandler(sceneData, sink),
                    scripts);
                LovePlusFriendStateCommands.Bind(
                    runtime,
                    LovePlusFriendStateProcessOwners.ForProgression(progression, scenarioState));
                string enteredHeroine = null;
                runtime.ScriptCallStarted += (_, target) =>
                {
                    foreach (var heroineName in heroineNames)
                    {
                        if (documents[heroineName].objects.Contains(target))
                        {
                            enteredHeroine = heroineName;
                        }
                    }
                };

                var status = runtime.Start(documents["p000"].RequireObject(0));
                var originalChoiceIndex = 0;
                var resumeCount = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumeCount++ < 1000)
                {
                    var ticket = runtime.PendingTicket;
                    if (ticket.Kind != ScenarioTicketKind.Choice)
                    {
                        status = runtime.Resume(ticket);
                        continue;
                    }

                    int selectedIndex;
                    if (ticket.ChoiceResultEncoding == ScenarioChoiceResultEncoding.ZeroBased)
                    {
                        selectedIndex = girl;
                        profile.SetCharacter(girl);
                    }
                    else
                    {
                        selectedIndex = originalChoiceIndex == 0 ? girl : girl % 2;
                        originalChoiceIndex++;
                    }
                    status = runtime.Resume(ticket, ticket.EncodeChoiceIndex(selectedIndex));
                }

                Require(enteredHeroine == heroineNames[girl],
                    $"p000 character result {girl} entered {enteredHeroine ?? "<none>"}.");
                Require(status == ScenarioRuntimeStatus.Completed,
                    $"p000 {heroineNames[girl]} branch did not complete: {runtime.Error}");
                Require(profile.RoomStyle == expectedRoomStyles[girl] &&
                        profile.FirstPersonStyle == girl % 2 &&
                        profile.Character == girl,
                    $"p000 choices did not persist their original constants for {heroineNames[girl]}.");
                Require(
                    Enumerable.Range(0, LovePlusProgressionState.GirlCount).All(index =>
                        LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)index), scenarioState) == (index == girl)),
                    $"p000 {heroineNames[girl]} did not write exactly one heroine's " +
                    "original introduction flag row.");
                Require(
                    scenarioState.ReadEncounterLog(0) == girl &&
                    scenarioState.SnapshotEncounterLog().Skip(1).All(value =>
                        value == ScenarioGameState.EmptyEncounterLogEntry),
                    $"p000 {heroineNames[girl]} did not write the original encounter log.");
                if (girl == 0)
                {
                    manakaOpeningState = scenarioState.CaptureSnapshot();
                }

                var save = LovePlusSaveCodec.Capture(
                    progression, scenarioState, girl + 1,
                    DateTimeOffset.Parse("2026-07-19T00:00:00Z"));
                var restored = LovePlusSaveCodec.Restore(
                    LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
                Require(restored.Progression.OpeningProfile.RoomStyle == expectedRoomStyles[girl] &&
                        restored.Progression.OpeningProfile.FirstPersonStyle == girl % 2 &&
                        restored.Progression.OpeningProfile.Character == girl &&
                        LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)girl), restored.ScenarioState) &&
                        restored.ScenarioState.ReadEncounterLog(0) == girl,
                    $"Save v1 did not round-trip p000 opening state for {heroineNames[girl]}.");
            }

            TestRemainingFirstAppearanceScripts(
                scripts,
                sceneData,
                manakaOpeningState);
        }

        private static void TestRemainingFirstAppearanceScripts(
            ScenarioScriptCatalog scripts,
            SceneDataPresentationCatalog sceneData,
            ScenarioGameStateSnapshot manakaOpeningState)
        {
            Require(manakaOpeningState != null,
                "p000 Manaka opening state was not captured.");
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            state.RestoreSnapshot(manakaOpeningState);
            var abilities = new LovePlusPlayerAbilityState(state);
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var cases = new[]
            {
                (Girl: 1, Slot: 0, Category: (byte)0x0d),
                (Girl: 2, Slot: 1, Category: (byte)0x0e)
            };

            foreach (var testCase in cases)
            {
                var selected = resolver.ResolveBeforeActionEvent(
                    progression,
                    state,
                    abilities,
                    dayKind: 1,
                    slot: testCase.Slot,
                    action: new LovePlusScheduleAction(testCase.Category));
                Require(selected != null && selected.HeroineIndex == testCase.Girl,
                    $"original first-appearance query did not select girl {testCase.Girl}.");
                var routeHigh = checked((uint)(selected.Token >> 32));
                var routeLow = unchecked((uint)selected.Token) & 0xffff0000u;
                var entrySelector = checked((int)(selected.Token & 0xffffu));
                Require(scripts.TryResolve(routeHigh, routeLow, out var scenarioObject),
                    $"first-appearance token 0x{selected.Token:x16} has no script route.");

                var sink = new RecordingPresentationSink();
                var commands = LovePlusNativeCommands.CreateDefault(
                    sink, sceneDataCatalog: sceneData);
                commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
                commands.Register(128, _ => ScenarioCommandResult.Completed(0), replace: true);
                var runtime = new ScenarioRuntime(
                    state,
                    commands,
                    new SceneDataPresentationDispatchHandler(sceneData, sink),
                    scripts);
                LovePlusFriendStateCommands.Bind(
                    runtime,
                    LovePlusFriendStateProcessOwners.ForProgression(progression, state));
                var status = runtime.Start(scenarioObject, entrySelector);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 5000)
                {
                    var ticket = runtime.PendingTicket;
                    var value = ticket.Kind == ScenarioTicketKind.Choice
                        ? ticket.EncodeChoiceIndex(0)
                        : 0u;
                    status = runtime.Resume(ticket, value, 500000);
                }
                Require(status == ScenarioRuntimeStatus.Completed,
                    $"first-appearance script for girl {testCase.Girl} failed: " +
                    runtime.Error);
                Require(
                    Enumerable.Range(0, testCase.Girl + 1).All(index =>
                        LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)index), state)) &&
                    Enumerable.Range(testCase.Girl + 1,
                        LovePlusProgressionState.GirlCount - testCase.Girl - 1)
                        .All(index => !LovePlusFriendModeNativeRules
                            .IsEncounterHeroineAvailable(checked((uint)index), state)),
                    $"first-appearance script for girl {testCase.Girl} wrote wrong flags.");
                Require(state.ReadEncounterLog(0) == testCase.Girl,
                    $"first-appearance script for girl {testCase.Girl} missed encounter log.");
            }

            Require(state.SnapshotEncounterLog().Take(3).SequenceEqual(new[] { 2, 1, 0 }),
                "three real first-appearance scripts did not preserve native encounter order.");
        }

        internal static void ExecuteFriendFirstAppearanceTokenForTest(
            ulong token,
            ScenarioGameState state,
            int? openingGirl = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scenarioDirectory = Path.Combine(
                repository, "resource", "scripts", "events", "scenarios");
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");
            var closure = new[]
            {
                (Name: "p000", SceneId: "lp2:script:p000"),
                (Name: "t000", SceneId: "lp2:script:t000"),
                (Name: "k000", SceneId: "lp2:script:k000"),
                (Name: "a000", SceneId: "lp2:script:a000"),
                (Name: "p800", SceneId: "lp2:script:p800"),
                (Name: "p900", SceneId: "lp2:script:p900")
            };
            var documents = closure.ToDictionary(
                value => value.Name,
                value => ScenarioIrDocument.FromJson(File.ReadAllText(Path.Combine(
                    scenarioDirectory,
                    $"script_{value.Name}.annotated.scenario.json"))),
                StringComparer.Ordinal);
            var scripts = new ScenarioScriptCatalog();
            var sceneData = new SceneDataPresentationCatalog();
            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                foreach (var member in closure)
                {
                    var document = SelectOpeningClosureObjects(
                        member.Name, documents[member.Name]);
                    scripts.Add(document);
                    sceneData.Add(document, reader.ReadScene(member.SceneId));
                }
            }

            var routeHigh = checked((uint)(token >> 32));
            var routeLow = unchecked((uint)token) & 0xffff0000u;
            var entrySelector = checked((int)(token & 0xffffu));
            Require(scripts.TryResolve(routeHigh, routeLow, out var scenarioObject),
                $"first-appearance token 0x{token:x16} has no script route.");
            var sink = new RecordingPresentationSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                sink, sceneDataCatalog: sceneData);
            commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
            commands.Register(128, _ => ScenarioCommandResult.Completed(0), replace: true);
            if (openingGirl.HasValue)
            {
                // The profile selection UI owns command 292 in the player.
                // Only that UI response is substituted; script flag/encounter
                // writes continue through the original command handlers.
                commands.Register(292, _ => ScenarioCommandResult.Completed(
                    checked((uint)openingGirl.Value)), replace: true);
            }
            var runtime = new ScenarioRuntime(
                state,
                commands,
                new SceneDataPresentationDispatchHandler(sceneData, sink),
                scripts);
            var helperProgression = new LovePlusProgressionState();
            LovePlusFriendStateCommands.Bind(
                runtime,
                LovePlusFriendStateProcessOwners.ForProgression(helperProgression, state));
            var status = runtime.Start(scenarioObject, entrySelector);
            var resumes = 0;
            while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 5000)
            {
                var ticket = runtime.PendingTicket;
                var value = ticket.Kind == ScenarioTicketKind.Choice
                    ? ticket.EncodeChoiceIndex(
                        openingGirl.HasValue &&
                        ticket.ChoiceResultEncoding ==
                            ScenarioChoiceResultEncoding.ZeroBased
                            ? openingGirl.Value
                            : 0)
                    : 0u;
                status = runtime.Resume(ticket, value, 500000);
            }
            Require(status == ScenarioRuntimeStatus.Completed,
                $"first-appearance token 0x{token:x16} failed: {runtime.Error}");
        }

        private static void TestCompatibilityFallbackPolicy()
        {
            const uint functionId = 999;
            const string reason = "Synthetic presentation-only smoke command.";
            var scenario = new ScenarioObjectIr
            {
                index = 102,
                entry_points = new[]
                {
                    new ScenarioEntryPoint { index = 0, selector = 0, target = "L_compat", code_offset = 0 }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_compat",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function_id = functionId,
                                function = "syntheticPresentationCommand",
                                argument_count = 0,
                                source_offsets = new[] { 50 },
                                arguments = Array.Empty<ScenarioArgument>()
                            }
                        },
                        state_out = StateOut(OperationResult(50)),
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) }
                    }
                }
            };

            var strictCommands = new NativeCommandRegistry()
                .RegisterDevelopmentNoOp(functionId, reason);
            var strictRuntime = new ScenarioRuntime(new ScenarioGameState(), strictCommands);
            var status = strictRuntime.Start(scenario);
            Require(status == ScenarioRuntimeStatus.Faulted &&
                    strictRuntime.Error is NotSupportedException &&
                    strictRuntime.Error.Message.Contains("fallback exists but is disabled"),
                "Development fallback leaked into the strict/release registry.");

            var developmentCommands = new NativeCommandRegistry(enableDevelopmentFallbacks: true)
                .RegisterDevelopmentNoOp(functionId, reason);
            NativeCommandCompatibilityFallback applied = null;
            developmentCommands.CompatibilityFallbackApplied += (_, fallback) => applied = fallback;
            var developmentRuntime = new ScenarioRuntime(
                new ScenarioGameState(), developmentCommands);
            status = developmentRuntime.Start(scenario);
            Require(status == ScenarioRuntimeStatus.Completed && applied != null &&
                    applied.FunctionId == functionId && applied.Action == "record_and_noop" &&
                    applied.Reason == reason,
                "Explicit development compatibility fallback was not recorded and applied.");
        }

        private static void TestProgressionEventAndSave(string repository)
        {
            var state = new ScenarioGameState();
            state.WriteGlobal(7, 123);
            state.WriteU8Flag(42, 250);

            var progression = new LovePlusProgressionState(day: 12, dayPart: 2);
            progression.Relationship(1).AddFriendship(5);
            progression.Relationship(1).AddTokimeki(7);

            var eventCatalogPath = Path.Combine(
                repository, "resource", "scripts", "events", "event_catalog_v1.json");
            var eventCatalogJson = File.ReadAllText(eventCatalogPath);
            var eventCatalogDocument = LovePlusEventCatalogDocument.FromJson(
                eventCatalogJson);
            var catalog = eventCatalogDocument.ToRuntimeCatalog();
            Require(catalog.Definitions.Count == 3,
                "Event Catalog v1 unexpectedly promoted inventory objects to schedulable events.");
            Require(catalog.Definitions.All(value => !string.IsNullOrWhiteSpace(value.ScenarioIr)),
                "Event Catalog v1 contains a definition without a Scenario IR resource path.");
            var dueEvent = catalog.Definitions.Single(
                value => value.EventId == "fixture:a035:object12");
            Require(dueEvent.EventId == "fixture:a035:object12" &&
                    dueEvent.SceneId == "lp2:NLP_01:a035" && dueEvent.ObjectIndex == 12,
                "Generated Event Catalog v1 did not preserve the curated fixture identity.");

            var identityMismatch = JObject.Parse(eventCatalogJson);
            identityMismatch["definitions"][0]["source_object_id"] =
                "lp2:NLP_01:a035:object:9999";
            var identityMismatchRejected = false;
            try
            {
                LovePlusEventCatalogDocument.FromJson(identityMismatch.ToString())
                    .ToRuntimeCatalog();
            }
            catch (FormatException)
            {
                identityMismatchRejected = true;
            }
            Require(identityMismatchRejected,
                "Event Catalog loader accepted a mismatched source object identity.");

            var missingEvidence = JObject.Parse(eventCatalogJson);
            missingEvidence["definitions"][0]["evidence"]["original_event_role"] = "";
            var missingEvidenceRejected = false;
            try
            {
                LovePlusEventCatalogDocument.FromJson(missingEvidence.ToString())
                    .ToRuntimeCatalog();
            }
            catch (FormatException)
            {
                missingEvidenceRejected = true;
            }
            Require(missingEvidenceRejected,
                "Event Catalog loader accepted a definition without complete evidence.");

            Require(catalog.SelectNext(progression, state) == null,
                "Event Catalog ignored the required bit-flag gate.");
            var insufficientRelationship = new LovePlusProgressionState(day: 12, dayPart: 2);
            state.WriteBitFlag(900, 1);
            Require(catalog.SelectNext(insufficientRelationship, state) == null,
                "Event Catalog ignored the relationship gate.");
            var priorityProbe = new LovePlusEventDefinition(
                "fixture:priority-probe",
                dueEvent.SceneId,
                dueEvent.ObjectIndex,
                dueEvent.EntrySelector,
                dueEvent.NotBeforeDay,
                dueEvent.NotAfterDay,
                dueEvent.DayPart,
                dueEvent.GirlSelector,
                dueEvent.MinimumFriendship,
                dueEvent.MinimumTokimeki,
                dueEvent.Priority + 1,
                dueEvent.Repeatable,
                dueEvent.RequiredBitFlags);
            var orderingCatalog = new LovePlusEventCatalog(new[] { dueEvent, priorityProbe });
            Require(orderingCatalog.SelectNext(progression, state) == priorityProbe,
                "Event Catalog priority ordering is not deterministic.");
            var wrongDate = new LovePlusProgressionState(day: 13, dayPart: 2);
            wrongDate.Relationship(1).AddFriendship(5);
            Require(catalog.SelectNext(wrongDate, state) == null,
                "Event Catalog ignored the original-evidence-bounded date gate.");

            var scenarioPath = Path.Combine(
                repository, "resource", "scripts", "native_commands", "samples",
                "NLP_01_a035_object12.annotated.scenario.json");
            var scenarioDocument = ScenarioIrDocument.FromJson(File.ReadAllText(scenarioPath));
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(215, _ => ScenarioCommandResult.Completed(0), replace: true);
            commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
            var session = new LovePlusEventSession(progression, state, commands);
            Require(session.TryStartNext(
                    catalog,
                    definition => scenarioDocument.RequireObject(definition.ObjectIndex),
                    out var selectedEvent),
                "Eligible event was not selected.");
            Require(selectedEvent == dueEvent && session.Runtime.Status == ScenarioRuntimeStatus.Suspended &&
                    session.Runtime.PendingTicket.Kind == ScenarioTicketKind.Motion &&
                    session.Runtime.PendingTicket.Payload == 695,
                "Event scheduler did not execute the highest-priority eligible event.");
            Require(!session.CanSave,
                "Suspended event incorrectly exposed an event-boundary save point.");
            var midEventSaveRejected = false;
            try
            {
                LovePlusSaveCodec.Capture(progression, state, revision: 0);
            }
            catch (InvalidOperationException)
            {
                midEventSaveRejected = true;
            }
            Require(midEventSaveRejected,
                "Save v1 accepted a suspended ScenarioRuntime continuation.");
            var status = session.Resume(session.Runtime.PendingTicket);
            Require(status == ScenarioRuntimeStatus.Suspended && !session.CanSave &&
                session.Runtime.PendingTicket.Kind == ScenarioTicketKind.Timer &&
                session.Runtime.PendingTicket.Payload == 67, "a035 event did not wait on its timer.");
            status = session.Resume(session.Runtime.PendingTicket);
            Require(status == ScenarioRuntimeStatus.Suspended && !session.CanSave &&
                session.Runtime.PendingTicket.Kind == ScenarioTicketKind.Motion &&
                session.Runtime.PendingTicket.Payload == 33, "a035 event did not wait on its final model task.");
            status = session.Resume(session.Runtime.PendingTicket);
            Require(status == ScenarioRuntimeStatus.Completed && session.CanSave &&
                    progression.HasCompletedEvent(dueEvent.EventId),
                "Real a035 event did not commit after resume.");
            Require(state.ReadBitFlag(2164262463) == 1,
                "Real a035 event side effect did not reach persistent scenario state.");
            Require(catalog.SelectNext(progression, state) == null,
                "Completed/ineligible events were selected again.");

            progression.Calendar.AdvanceDayPart();
            progression.Calendar.AdvanceDayPart();
            Require(progression.Calendar.Day == 13 && progression.Calendar.DayPart == 0,
                "Calendar day-part rollover failed.");

            var firstSave = LovePlusSaveCodec.Capture(
                progression,
                state,
                revision: 1,
                savedAt: DateTimeOffset.Parse("2026-07-18T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(firstSave)));
            Require(restored.Revision == 1 && restored.Progression.Calendar.Day == 13 &&
                    restored.Progression.Relationship(1).Friendship == 5 &&
                    restored.Progression.Relationship(1).Tokimeki == 7 &&
                    restored.Progression.HasCompletedEvent(dueEvent.EventId) &&
                    restored.ScenarioState.ReadGlobal(7) == 123 &&
                    restored.ScenarioState.ReadBitFlag(2164262463) == 1 &&
                    restored.ScenarioState.ReadU8Flag(42) == 250,
                "Save v1 JSON round trip lost progression or ScenarioGameState data.");

            var directory = Path.Combine(
                Path.GetTempPath(), "loveplus-save-smoke-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var unsafeSlotRejected = false;
                try
                {
                    store.Save("../escape", firstSave);
                }
                catch (ArgumentException)
                {
                    unsafeSlotRejected = true;
                }
                Require(unsafeSlotRejected, "Save store accepted an unsafe slot path.");
                store.Save("slot_0", firstSave);
                state.WriteGlobal(7, 456);
                progression.Relationship(1).AddFeeling(4);
                store.Save(
                    "slot_0",
                    LovePlusSaveCodec.Capture(
                        progression,
                        state,
                        revision: 2,
                        savedAt: DateTimeOffset.Parse("2026-07-18T00:01:00Z")));
                File.WriteAllText(Path.Combine(directory, "slot_0.json"), "{corrupt");
                var recovered = LovePlusSaveCodec.Restore(store.Load("slot_0"));
                Require(recovered.Revision == 1 &&
                        recovered.ScenarioState.ReadGlobal(7) == 123 &&
                        recovered.Progression.Relationship(1).Feeling == 128,
                    "Save store did not recover the previous validated generation.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            var persistentDirectory = Path.Combine(
                Path.GetTempPath(), "loveplus-persistent-session-smoke-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(
                    new LovePlusJsonSaveStore(persistentDirectory),
                    localNowProvider: () => new DateTime(2026, 12, 1));
                Require(!persistent.TryLoad() && persistent.Revision == 0 &&
                        persistent.Progression.Calendar.Day == 0,
                    "Fresh persistent session did not start as a new game.");
                persistent.StartNewGame(
                    new LovePlusPlayerProfile(
                        "测试", "季节", "てすと", "きせつ", 7, 28));
                Require(
                    persistent.Progression.Calendar.Day == 0 &&
                    persistent.Progression.OpeningProfile.InitialSeason == 3 &&
                    persistent.Progression.Calendar.OriginalDate.Year == 2026 &&
                    persistent.Progression.Calendar.OriginalDate.Month == 12 &&
                    persistent.Progression.Calendar.OriginalDate.Day == 1,
                    "Winter new game did not capture the device-local calendar date.");
                persistent.Progression.Relationship(0).AddFriendship(3);
                persistent.BeginEvent("fixture:persistent-event");
                var activeSaveRejected = false;
                try
                {
                    persistent.Save(DateTimeOffset.Parse("2026-07-18T01:00:00Z"));
                }
                catch (InvalidOperationException)
                {
                    activeSaveRejected = true;
                }
                Require(activeSaveRejected,
                    "Persistent session saved while an event was active.");
                persistent.CompleteEvent(recordCompletion: true);
                var persistentSave = persistent.Save(
                    DateTimeOffset.Parse("2026-07-18T01:00:00Z"));
                Require(persistentSave.revision == 1 && persistent.HasLoadedSave,
                    "Persistent session did not create revision one.");

                var reloaded = new LovePlusPersistentSession(
                    new LovePlusJsonSaveStore(persistentDirectory),
                    localNowProvider: () => new DateTime(2026, 12, 1));
                Require(reloaded.TryLoad() && reloaded.Revision == 1 &&
                        reloaded.Progression.Relationship(0).Friendship == 3 &&
                        reloaded.Progression.OpeningProfile.InitialSeason == 3 &&
                        reloaded.Progression.Calendar.OriginalDate.Month == 12 &&
                        reloaded.Progression.HasCompletedEvent("fixture:persistent-event"),
                    "Persistent session did not restore progression through the mobile coordinator.");
                reloaded.Save(DateTimeOffset.Parse("2026-07-18T01:01:00Z"));
                Require(reloaded.Revision == 2,
                    "Persistent session revision did not advance monotonically.");
                reloaded.StartNewGame();
                Require(!reloaded.TryLoad() && reloaded.Revision == 0 &&
                        reloaded.Progression.Relationship(0).Friendship == 0 &&
                        reloaded.Progression.OpeningProfile.InitialSeason == 3 &&
                        reloaded.Progression.Calendar.OriginalDate.Month == 12,
                    "New game did not delete both persistent save generations.");
            }
            finally
            {
                if (Directory.Exists(persistentDirectory))
                {
                    Directory.Delete(persistentDirectory, recursive: true);
                }
            }
        }

        private static void TestDialogueTextResolver()
        {
            var resolver = new LovePlusDialogueTextResolver(
                new LovePlusDialogueProfile(
                    "姓<&", "名>", "呼び名", "新しい呼び名", "俺", "彼女",
                    "愛花", "寧々", "凛子"));
            var resolved = resolver.Resolve(
                "▲苗字▲▲名前▲、▲主人公＊▲。●も▲高嶺＊＊▲が好き▼", true);
            Require(
                resolved.Text ==
                    "姓&lt;&amp;名&gt;、呼び名。俺も愛花が好き<color=#FF6B8A>♥</color>" &&
                resolved.IsFullyResolved,
                "Dialogue profile substitution, pronoun, heart, or rich-text escaping failed.");
            var unknown = resolver.Resolve("▲デート場所▲で▲時刻▲", false);
            Require(unknown.Text == "▲デート場所▲で▲時刻▲" &&
                    unknown.UnresolvedTokens.SequenceEqual(new[] { "デート場所", "時刻" }),
                "Dynamic dialogue tokens were not preserved and reported deterministically.");
            var demo = new LovePlusDialogueTextResolver(
                LovePlusDialogueProfile.CreateDemo("僕"));
            var demoName = demo.Resolve(
                "▲苗字▲　▲名前▲／▲主人公＊▲／▲新主人公▲／●", false);
            Require(
                demoName.Text == "Richard／Richard／Richard／僕" &&
                demoName.IsFullyResolved,
                "temporary Richard demo name duplicated or left a profile marker unresolved.");
            var chinese = new LovePlusDialogueTextResolver(
                new LovePlusDialogueProfile(
                    "王", "小明", "小明", "小明", "我", "她",
                    "爱花", "宁宁", "凛子"));
            var chineseIntroduction = chinese.Resolve(
                "是的。我叫▲苗字▲　▲名前▲。", false);
            Require(
                chineseIntroduction.Text == "是的。我叫王　小明。" &&
                chineseIntroduction.IsFullyResolved,
                "V2.2.1 Chinese family/given-name placeholders were not preserved.");
        }

        private static void TestPresentationSelectorLayout(string repository)
        {
            var path = Path.Combine(
                repository,
                "resource",
                "animations",
                "runtime",
                "unity_presentation_v3.json");
            var document = LovePlusPresentationDocument.FromJson(File.ReadAllText(path));
            Require(
                document.motion_selectors.Length == 1370 &&
                document.motion_runtime_group_count == 9,
                "Presentation selector database did not preserve the verified 1370 x 9 layout.");
            Require(
                document.TryGetMotionTarget(0, 0, 0, out var first) &&
                first.runtime_group == 0 &&
                first.native_logical_package == 2581 &&
                first.package_id == 2573 &&
                first.phase_groups.Select(value => value.primary)
                    .SequenceEqual(new[] { "m_01060_00" }),
                "Presentation selector group 0 lookup failed.");
            Require(
                document.TryGetMotionTarget(0, LovePlusCharacterAxes.PresentationAxisFromStoryGirl(2), 0, out var nene) &&
                nene.runtime_group == 2 &&
                nene.native_logical_package == 2582 &&
                nene.package_id == 2574 &&
                nene.phase_groups.Select(value => value.primary)
                    .SequenceEqual(new[] { "m_01062_00" }),
                "Nene's model axis was used as the Script2Motion girl.");
            Require(
                document.TryGetMotionTarget(531, 0, 0, out var selector531) &&
                selector531.native_logical_package == 2806 &&
                selector531.package_id == 2798 &&
                selector531.portable_distinct_phase_sequence.SequenceEqual(new[] { 1 }) &&
                selector531.phase_groups[0].primary == "m_07020_10",
                "Presentation selector 531 did not preserve its exact initial phase.");
            Require(
                document.TryGetMotionTarget(93, 0, 0, out var selector93) &&
                selector93.native_logical_package == 2804 &&
                selector93.package_id == 2796 &&
                selector93.portable_distinct_phase_sequence.SequenceEqual(new[] { 1, 2, 3 }) &&
                selector93.phase_groups.Select(value => value.raw_resource_group_id)
                    .SequenceEqual(new[] { 1, 2, 3 }) &&
                selector93.phase_groups.Select(value => value.primary).SequenceEqual(
                    new[] { "m_07010_30", "m_07010_31", "m_07010_32" }),
                "Presentation selector 93 did not preserve its three-phase body sequence.");
            Require(
                document.TryGetMotionTarget(78, 0, 0, out var selector78) &&
                selector78.native_logical_package == 2817 &&
                selector78.package_id == 2809 &&
                selector78.phase_groups.Select(value => value.primary).SequenceEqual(
                    new[] { "m_07062_30", "m_07062_31", "m_07062_32" }) &&
                selector78.phase_groups[0].primary_pack_descriptor_index_one_based == 1 &&
                selector78.phase_groups.All(value =>
                    value.auxiliaries.Length == 0 &&
                    value.parallel_auxiliary_descriptor_indices_one_based.Length == 0),
                "Presentation selector 78 did not preserve its native three-phase body track.");
            Require(
                document.TryGetMotionTarget(1349, 0, 0, out var faceTable) &&
                faceTable.native_logical_package == 3556 &&
                faceTable.package_id == 3548 &&
                faceTable.phase_groups.Select(value => value.primary)
                    .SequenceEqual(new[] { "m_32560_00" }) &&
                faceTable.grouping_status == "native_pack_descriptor_groups",
                "High selector native package binding was not preserved.");
            Require(
                !document.TryGetMotionTarget(1370, 0, 0, out _),
                "Presentation selector accepted a value rejected by original ARM lookup.");
        }

        private static void TestOpeningMotionPackContract(string repository)
        {
            var path = Path.Combine(
                repository, "resource", "animations", "runtime",
                "opening_motion_pack_v1.json");
            var contract = JObject.Parse(File.ReadAllText(path));
            var characters = (JArray)contract["characters"];
            Require((string)contract["schema"] == "loveplus-opening-motion-pack-v1" &&
                    (int)contract["motion_call_count"] == 189 &&
                    (int)contract["unresolved_selector_count"] == 0 &&
                    (bool)contract["all_required_clips_packaged"] &&
                    characters.Count == 3,
                "Opening motion pack did not preserve the complete three-route closure.");

            var expected = new[]
            {
                (Name: "manaka", Calls: 48, Selectors: 15, Required: 19, Assembled: 69),
                (Name: "rinko", Calls: 41, Selectors: 10, Required: 22, Assembled: 72),
                (Name: "nene", Calls: 100, Selectors: 37, Required: 39, Assembled: 89)
            };
            foreach (var row in expected)
            {
                var character = characters.Single(value =>
                    (string)value["character"] == row.Name);
                var output = character["output"];
                Require((int)character["motion_call_count"] == row.Calls &&
                        ((JArray)character["selectors"]).Count == row.Selectors &&
                        ((JArray)character["bindings"]).Count == row.Selectors &&
                        ((JArray)character["required_clips"]).Count == row.Required &&
                        ((JArray)character["missing_clips"]).Count == 0 &&
                        (int)output["assembled_clip_count"] == row.Assembled &&
                        (bool)output["all_required_clips_packaged"] &&
                        File.Exists(Path.Combine(repository, (string)output["glb"])) &&
                        File.Exists(Path.Combine(repository, (string)output["report"])) &&
                        File.Exists(Path.Combine(repository, (string)output["manifest"])),
                    $"Opening motion pack is incomplete for {row.Name}.");
            }
        }

        private static void TestSceneDataDispatchFixtures(string repository)
        {
            var eventCatalogPath = Path.Combine(
                repository, "resource", "scripts", "events", "event_catalog_v1.json");
            var catalog = LovePlusEventCatalogDocument.FromJson(
                File.ReadAllText(eventCatalogPath)).ToRuntimeCatalog();
            var indexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data", "scene_data_index_v1.json");
            var packPath = Path.Combine(
                repository, "resource", "scripts", "scene_data", "loveplus_scene_data_v1.pack");

            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                var dailyEvent = catalog.Definitions.Single(
                    value => value.EventId == "fixture:t028:object11:dialogue");
                var dailyScene = reader.ReadScene(dailyEvent.SceneId);
                var dailyObject = dailyScene.RequireObject(dailyEvent.ObjectIndex);
                var dailyPresentation = new SceneDataPresentationBinding(dailyObject);
                var dailySink = new RecordingPresentationSink();
                var dailyDispatch = new SceneDataPresentationDispatchHandler(
                    new SceneDataDispatchBinding(dailyObject),
                    dailyPresentation,
                    dailySink);
                var dailyCommands = LovePlusNativeCommands.CreateDefault(
                    dailySink, dailyPresentation);
                dailyCommands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
                dailyCommands.Register(33, _ => ScenarioCommandResult.Completed(), replace: true);
                var dailyScenario = ScenarioIrDocument.FromJson(File.ReadAllText(
                    Path.Combine(repository, dailyEvent.ScenarioIr)));
                var dailyTokenTarget = ScenarioIrDocument.FromJson(File.ReadAllText(
                    Path.Combine(
                        repository,
                        "resource", "scripts", "events", "scenarios",
                        "NLP_01_t800_object1.annotated.scenario.json")));
                var dailyScripts = new ScenarioScriptCatalog().Add(dailyTokenTarget);
                var dailyProgression = new LovePlusProgressionState(day: 13, dayPart: 0);
                var dailyState = new ScenarioGameState();
                var dailySession = new LovePlusEventSession(
                    dailyProgression,
                    dailyState,
                    dailyCommands,
                    dailyDispatch,
                    dailyScripts);
                Require(dailySession.TryStartNext(
                        catalog,
                        definition => dailyScenario.RequireObject(definition.ObjectIndex),
                        out var selectedDaily),
                    "Generated multi-dialogue fixture was not selected.");
                var dialogueResumeCount = 0;
                var timerResumeCount = 0;
                // The Token64 child waits on 531 before returning to object 11.
                var modelTasks = new uint[] { 531, 629, 76, 93, 78, 91, 81, 75, 76 };
                var modelTaskIndex = 0;
                while (dailySession.Runtime.Status == ScenarioRuntimeStatus.Suspended)
                {
                    var ticket = dailySession.Runtime.PendingTicket;
                    if (ticket.Kind == ScenarioTicketKind.Dialogue)
                    {
                        dialogueResumeCount++;
                    }
                    else if (ticket.Kind == ScenarioTicketKind.Timer)
                    {
                        timerResumeCount++;
                    }
                    else if (ticket.Kind == ScenarioTicketKind.Motion)
                    {
                        Require(ticket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                            modelTaskIndex < modelTasks.Length && ticket.Payload == modelTasks[modelTaskIndex],
                            $"Multi-dialogue fixture returned an unexpected motion ticket {ticket.Payload} at {modelTaskIndex}.");
                        modelTaskIndex++;
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"Multi-dialogue fixture suspended on an unexpected {ticket.Kind} ticket.");
                    }
                    Require(dialogueResumeCount <= 10,
                        "Multi-dialogue fixture emitted too many dialogue tickets.");
                    Require(timerResumeCount <= 2,
                        "Token64 target emitted too many timer tickets.");
                    dailySession.Resume(ticket);
                }
                Require(selectedDaily == dailyEvent && dialogueResumeCount == 10 &&
                        timerResumeCount == 2 && modelTaskIndex == modelTasks.Length &&
                        dailySession.Runtime.Status == ScenarioRuntimeStatus.Completed &&
                        dailyProgression.HasCompletedEvent(dailyEvent.EventId),
                    "Multi-dialogue fixture did not execute and commit.");
                Require(dailySink.Motions.Contains(531) && dailySink.Faces.Contains(1),
                    "Resolved t800/object1 token target did not execute its presentation calls.");
                Require(dailySink.Dialogues.Count == 10 &&
                        dailySink.Dialogues.Sum(line => line.VoiceCues.Count) == 11,
                    "SceneData dispatch did not bind ten dialogue records and eleven voice cues.");
                Require(dailySink.Voices.Count == 0,
                    "SceneData dispatch guessed embedded voice sequencing instead of exposing cues.");
                Require(dailySink.VoiceSequences.Count ==
                            dailySink.Dialogues.Count(value => value.VoiceCues.Count > 0) &&
                        dailySink.VoiceSequences.Sum(value => value.Count) == 11,
                    "Single-record dispatch did not expose all ordered voice-cue sequences.");

                var voiceLedLine = dailySink.Dialogues.First(
                    value => value.VoiceCues.Count > 0);
                var voiceLedRecord = dailyObject.records.Single(
                    value => value.id == voiceLedLine.RecordId);
                var dialogueCountBeforeVoice = dailySink.Dialogues.Count;
                Require(
                    dailyPresentation.PresentDialogueForVoice(
                        voiceLedLine.VoiceCues[0].VoiceId,
                        dailySink) &&
                    dailySink.Dialogues.Count == dialogueCountBeforeVoice + 1,
                    "A voice command did not pre-present its dialogue page.");
                dailyPresentation.PresentSingleRecord(
                    voiceLedRecord.index,
                    dailySink);
                Require(
                    dailySink.Dialogues.Count == dialogueCountBeforeVoice + 1,
                    "The explicit dispatch duplicated a page already presented by its voice command.");
                dailyPresentation.PresentSingleRecord(
                    voiceLedRecord.index,
                    dailySink);
                Require(
                    dailySink.Dialogues.Count == dialogueCountBeforeVoice + 2,
                    "Voice-page deduplication leaked into a later shared-record call.");

                // Type-4 records are selectable labels under state 16, but a
                // single state-15 dispatch presents the same record as a text
                // page. a002/object0 record3 also carries a real voice cue.
                var type4Object = reader.ReadScene("lp2:NLP_01:a002").RequireObject(0);
                var type4Sink = new RecordingPresentationSink();
                var type4Presentation = new SceneDataPresentationBinding(type4Object);
                var type4Dispatch = new SceneDataPresentationDispatchHandler(
                    new SceneDataDispatchBinding(type4Object),
                    type4Presentation,
                    type4Sink);
                var repeatedType4Operation =
                    new ScenarioOperation
                    {
                        op = "dispatch_id",
                        dispatch_id = 3,
                        source_offsets = new[] { 0 }
                    };
                var type4Result = type4Dispatch.Execute(
                        null,
                        repeatedType4Operation);
                Require(type4Result.IsSuspended &&
                        type4Result.Ticket.Kind == ScenarioTicketKind.Dialogue &&
                        type4Sink.Dialogues.Count == 1 &&
                        type4Sink.Dialogues[0].Speaker == string.Empty &&
                        type4Sink.Dialogues[0].Text.Contains("学校の校舎裏") &&
                        type4Sink.VoiceSequences.Count == 1 &&
                        type4Sink.VoiceSequences[0].Single().VoiceId == 61984,
                    "State-15 type-4 record was not presented as a voiced text page.");
                var repeatedType4Result = type4Dispatch.Execute(
                    null,
                    repeatedType4Operation);
                Require(
                    repeatedType4Result.IsSuspended &&
                    repeatedType4Result.Ticket.Kind == ScenarioTicketKind.Dialogue &&
                    type4Sink.Dialogues.Count == 2,
                    "A later call to the same shared text record created an invisible Dialogue wait.");

                // These original type-9 records look like dialogue in isolation,
                // but state 16 groups them as selectable labels and the bytecode
                // immediately reads argument[0]. Exercise both original branches.
                var type9SceneObject = reader.ReadScene("lp2:NLP_01:p073").RequireObject(0);
                var type9Scenario = ScenarioIrDocument.FromJson(File.ReadAllText(
                    Path.Combine(
                        repository,
                        "resource", "scripts", "events", "scenarios",
                        "NLP_01_p073_object0.annotated.scenario.json")));
                for (uint selection = 1; selection <= 2; selection++)
                {
                    var type9Sink = new RecordingPresentationSink();
                    var type9Presentation = new SceneDataPresentationBinding(type9SceneObject);
                    var type9Commands = LovePlusNativeCommands.CreateDefault(
                        type9Sink, type9Presentation);
                    type9Commands.Register(1, _ => ScenarioCommandResult.Completed(), replace: true);
                    type9Commands.Register(67, _ => ScenarioCommandResult.Completed(), replace: true);
                    var type9State = new ScenarioGameState();
                    var type9Runtime = new ScenarioRuntime(
                        type9State,
                        type9Commands,
                        new SceneDataPresentationDispatchHandler(
                            new SceneDataDispatchBinding(type9SceneObject),
                            type9Presentation,
                            type9Sink));
                    var type9Status = type9Runtime.Start(type9Scenario.RequireObject(0));
                    Require(type9Status == ScenarioRuntimeStatus.Suspended &&
                            type9Runtime.PendingTicket.Kind == ScenarioTicketKind.Dialogue,
                        "Type-9 fixture did not first present its single dialogue record.");
                    type9Status = type9Runtime.Resume(type9Runtime.PendingTicket);
                    Require(type9Status == ScenarioRuntimeStatus.Suspended &&
                            type9Runtime.PendingTicket.Kind == ScenarioTicketKind.Choice &&
                            type9Runtime.PendingTicket.Payload == 2 &&
                            type9Sink.Choices.Count == 2,
                        "Type-9 state-16 group was not presented as a two-label selection.");
                    type9Status = type9Runtime.Resume(type9Runtime.PendingTicket, selection);
                    Require(type9Status == ScenarioRuntimeStatus.Completed &&
                            type9State.ReadGlobal(0) == selection,
                        $"Type-9 selection {selection} did not write/read argument[0].");
                }

                var choiceEvent = catalog.Definitions.Single(
                    value => value.EventId == "fixture:t117:object10:choice");
                var choiceScene = reader.ReadScene(choiceEvent.SceneId);
                var choiceObject = choiceScene.RequireObject(choiceEvent.ObjectIndex);
                var choiceScenario = ScenarioIrDocument.FromJson(File.ReadAllText(
                    Path.Combine(repository, choiceEvent.ScenarioIr)));
                var expectedChoices = new[]
                {
                    "読み始めたばかりだ",
                    "１章まで読んだ",
                    "３章まで読んだ",
                    "５章まで読んだ",
                    "７章まで読んだ",
                    "９章まで読んだ",
                };
                for (uint selection = 1; selection <= (uint)expectedChoices.Length; selection++)
                {
                    var choicePresentation = new SceneDataPresentationBinding(choiceObject);
                    var choiceSink = new RecordingPresentationSink();
                    var choiceDispatch = new SceneDataPresentationDispatchHandler(
                        new SceneDataDispatchBinding(choiceObject),
                        choicePresentation,
                        choiceSink);
                    var choiceState = new ScenarioGameState();
                    var choiceProgression = new LovePlusProgressionState(day: 14, dayPart: 1);
                    var choiceSession = new LovePlusEventSession(
                        choiceProgression,
                        choiceState,
                        LovePlusNativeCommands.CreateDefault(choiceSink, choicePresentation),
                        choiceDispatch);
                    Require(choiceSession.TryStartNext(
                            catalog,
                            definition => choiceScenario.RequireObject(definition.ObjectIndex),
                            out var selectedChoice),
                        $"Generated choice fixture was not selected for branch {selection}.");
                    Require(selectedChoice == choiceEvent &&
                            choiceSession.Runtime.Status == ScenarioRuntimeStatus.Suspended &&
                            choiceSession.Runtime.PendingTicket.Kind == ScenarioTicketKind.Choice &&
                            choiceSession.Runtime.PendingTicket.Payload == 6 &&
                            choiceSession.Runtime.PendingTicket.ResumeValueBinding ==
                                ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult,
                        $"Choice branch {selection} did not suspend at the original dispatch group.");
                    Require(choiceSink.Choices.Select(value => value.Text)
                            .SequenceEqual(expectedChoices),
                        "SceneData dispatch group did not preserve the six original choices.");
                    if (selection == 1)
                    {
                        var invalidSelectionRejected = false;
                        try
                        {
                            choiceSession.Resume(choiceSession.Runtime.PendingTicket, 0);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            invalidSelectionRejected = true;
                        }
                        Require(invalidSelectionRejected &&
                                choiceSession.Runtime.Status == ScenarioRuntimeStatus.Suspended,
                            "Choice resume accepted zero or destroyed the pending VM state.");
                    }
                    var status = choiceSession.Resume(
                        choiceSession.Runtime.PendingTicket, selection);
                    Require(status == ScenarioRuntimeStatus.Completed &&
                            choiceProgression.HasCompletedEvent(choiceEvent.EventId),
                        $"Choice branch {selection} did not resume and commit.");
                    Require(choiceState.ReadU8Flag(0x04000219) == (selection - 1) * 2 &&
                            choiceState.ReadU8Flag(0x04000218) == 0,
                        $"Choice branch {selection} did not execute the original U8 flag writes.");
                }
            }
        }

        private static void TestGeneratedCompatibilityPolicy(string repository)
        {
            var policyPath = Path.Combine(
                repository, "resource", "scripts", "native_commands",
                "compatibility_policy_v1.json");
            var policyJson = File.ReadAllText(policyPath);
            var developmentCommands = new NativeCommandRegistry(
                    enableDevelopmentFallbacks: true)
                .ApplyDevelopmentCompatibilityPolicy(policyJson);

            Require(developmentCommands.DevelopmentNoOpCount == 53,
                "Generated compatibility policy development fallback count changed unexpectedly.");
            Require(developmentCommands.IsDevelopmentNoOpRegistered(6) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(7) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(9) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(15) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(49) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(69) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(259) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(426) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(440) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(473) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(522) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(459) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(584) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(585) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(619) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(623) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(624) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(648) &&
                    developmentCommands.IsDevelopmentNoOpRegistered(942),
                "Generated policy did not register known presentation fallbacks.");
            Require(!developmentCommands.IsDevelopmentNoOpRegistered(1) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(3) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(4) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(20) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(21) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(36) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(38) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(46) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(75) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(80) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(85) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(96) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(133) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(152) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(198) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(215) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(279) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(295) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(302) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(446) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(519) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(523) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(572) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(752) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(952) &&
                    !developmentCommands.IsDevelopmentNoOpRegistered(33),
                "Generated policy weakened a wait/state/unknown command boundary.");

            var strictRejectedPolicy = false;
            try
            {
                new NativeCommandRegistry().ApplyDevelopmentCompatibilityPolicy(policyJson);
            }
            catch (InvalidOperationException)
            {
                strictRejectedPolicy = true;
            }
            Require(strictRejectedPolicy,
                "Strict/release registry accepted a development compatibility policy.");
        }

        private static IEnumerable<uint> ConstantArguments(ScenarioOperation operation) =>
            (operation.arguments ?? Array.Empty<ScenarioArgument>())
            .Where(argument =>
                argument.value?.kind == "constant" && argument.value.value != null)
            .Select(argument => argument.value.value.Value<uint>());

        private static ScenarioExpression Constant(uint value) => new ScenarioExpression
        {
            kind = "constant", value = new JValue(value)
        };

        private static ScenarioOperation NativeCall(
            long functionId,
            string function,
            params ScenarioExpression[] values) => new ScenarioOperation
        {
            op = "call_native",
            function_id = functionId,
            function = function,
            argument_count = values.Length,
            source_offsets = new[] { 0, 1 },
            arguments = values.Select((value, index) => new ScenarioArgument
            {
                push_index = index,
                value = value
            }).ToArray()
        };

        private static ScenarioOperation SlotSnapshot(string domain, int slot, int sourceOffset) =>
            new ScenarioOperation
            {
                op = "slot_snapshot", domain = domain, slot = slot,
                source_offsets = new[] { sourceOffset }
            };

        private static ScenarioExpression SlotRead(string domain, int slot, int sourceOffset) => new ScenarioExpression
        {
            kind = "slot_read", domain = domain, slot = slot, source_offset = sourceOffset
        };

        private static ScenarioExpression Unary(string operation, ScenarioExpression operand) => new ScenarioExpression
        {
            kind = "unary", @operator = operation, operand = operand
        };

        private static ScenarioExpression Binary(
            string operation, ScenarioExpression left, ScenarioExpression right) => new ScenarioExpression
        {
            kind = "binary", @operator = operation, left = left, right = right
        };

        private static ScenarioExpression OperationResult(int sourceOffset) => new ScenarioExpression
        {
            kind = "operation_result", operation = "dispatch_id", source_offset = sourceOffset
        };

        private static ScenarioBlockState StateOut(ScenarioExpression accumulator) => new ScenarioBlockState
        {
            accumulator = accumulator,
            condition_flag = Constant(0)
        };

        private static string ExecutionTraceHash(
            LovePlusBcseqExecution execution,
            bool events)
        {
            var text = new StringBuilder();
            if (events)
            {
                foreach (var value in execution.Events)
                {
                    text.Append("E|").Append(value.Tick).Append('|')
                        .Append(value.Track).Append('|').Append(value.Kind).Append('|')
                        .Append(string.Join(",", value.Values)).Append('|')
                        .Append(value.SourceOffset).Append('\n');
                }
            }
            else
            {
                foreach (var value in execution.Tracks)
                {
                    text.Append("T|").Append(value.Track).Append('|')
                        .Append(value.EntryOffset).Append('|').Append(value.EndTick).Append('|')
                        .Append(value.LoopStartTick?.ToString() ?? "-").Append('|')
                        .Append(value.LoopEndTick?.ToString() ?? "-").Append('|')
                        .Append(value.TerminatedBy).Append('|')
                        .Append(value.ExecutedCommandCount).Append('\n');
                }
            }
            using (var sha256 = SHA256.Create())
            {
                var digest = sha256.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
                return string.Concat(digest.Select(value => value.ToString("x2")));
            }
        }

        private static bool ExecutionMatchesTrace(
            LovePlusBcseqExecution execution,
            LovePlusRandomPortableTraceData trace)
        {
            var duration = Math.Max(
                execution.Tracks.Max(value => value.EndTick),
                execution.Events.Max(value => value.Tick +
                    (value.Kind == "note" ? value.Values[2] : 0)));
            return execution.Events.Length == trace.event_count &&
                execution.Events.Count(value => value.Kind == "note") == trace.note_count &&
                execution.RandomValueCount == trace.random_value_count &&
                execution.Tracks.Length == trace.track_count &&
                execution.Tracks.Count(value => value.LoopStartTick.HasValue &&
                    value.LoopEndTick.HasValue) == trace.loop_track_count &&
                execution.Tracks.Count(value =>
                    value.TerminatedBy == "looping_note_finish_wait") ==
                    trace.looping_note_finish_wait_track_count &&
                duration == trace.duration_ticks &&
                execution.Tracks.Sum(value => value.EndTick) == trace.track_end_tick_sum &&
                ExecutionTraceHash(execution, true) == trace.event_trace_sha256 &&
                ExecutionTraceHash(execution, false) == trace.track_trace_sha256;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static bool MatchesSpotToday(
            LovePlusAudioDocument document,
            int queryId,
            DateTime calendar)
        {
            var method = typeof(LovePlusSpotBgmTodayData).GetMethod(
                "Matches",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            if (method == null)
            {
                throw new InvalidOperationException("LovePlus Today matcher is missing.");
            }
            return (bool)method.Invoke(
                document.spot_bgm.today_predicates,
                new object[] { queryId, calendar });
        }

        private sealed class ConstantDispatchHandler : IScenarioDispatchHandler
        {
            private readonly uint value;

            public ConstantDispatchHandler(uint value)
            {
                this.value = value;
            }

            public ScenarioCommandResult Execute(ScenarioRuntime runtime, ScenarioOperation operation)
            {
                return ScenarioCommandResult.Completed(value);
            }
        }

        private sealed class RecordingPresentationSink :
            IScenarioPresentationSink,
            IScenarioMotionQueuePresentationSink,
            IScenarioVoiceSequenceSink
        {
            public readonly List<uint> Voices = new List<uint>();
            public readonly List<uint> Motions = new List<uint>();
            public readonly List<uint> Faces = new List<uint>();
            public readonly List<uint> Backgrounds = new List<uint>();
            public readonly List<SceneDialogueLine> Dialogues = new List<SceneDialogueLine>();
            public readonly List<SceneChoiceCandidate> Choices = new List<SceneChoiceCandidate>();
            public readonly List<IReadOnlyList<SceneVoiceCue>> VoiceSequences =
                new List<IReadOnlyList<SceneVoiceCue>>();

            public void PlayVoice(uint voiceId) => Voices.Add(voiceId);

            public void PlayMotion(uint motionSelector, bool queued) => Motions.Add(motionSelector);

            public void EnqueueMotionCommand(uint motionSelector, IReadOnlyList<uint> arguments) =>
                Motions.Add(motionSelector);

            public void SetFace(uint faceSelector, bool queued) => Faces.Add(faceSelector);

            public void SetBackground(uint backgroundSelector) => Backgrounds.Add(backgroundSelector);

            public void ShowDialogue(SceneDialogueLine line) => Dialogues.Add(line);

            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
                Choices.AddRange(choices);

            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues) =>
                VoiceSequences.Add(cues.ToArray());

            public void StopVoiceSequence()
            {
            }
        }

        private sealed class RecordingCameraSink : IScenarioCameraSink
        {
            public sealed class CameraMove
            {
                public uint Selector;
                public uint Duration;
            }

            public readonly List<uint> SetSelectors = new List<uint>();
            public readonly List<CameraMove> Moves = new List<CameraMove>();
            public readonly List<uint> PanDelays = new List<uint>();
            public int ShakeCount;

            public void SetCamera(uint selector) => SetSelectors.Add(selector);

            public void MoveCamera(uint selector, uint durationMilliseconds) =>
                Moves.Add(new CameraMove
                {
                    Selector = selector,
                    Duration = durationMilliseconds
                });

            public void PanCamera(uint delayMilliseconds) =>
                PanDelays.Add(delayMilliseconds);

            public void ShakeCamera() => ShakeCount++;
        }

        private sealed class RecordingBackgroundSink : IScenarioBackgroundSink
        {
            public uint Selector;
            public uint OptionMask0;
            public uint OptionMask1;
            public uint OptionMask;

            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                Selector = selector;
                OptionMask0 = optionMask0;
                OptionMask1 = optionMask1;
                OptionMask = optionMask0 | optionMask1;
            }
        }

        private sealed class RecordingFashionSink : IScenarioFashionSink, IScenarioCapturedPresentBoxFashionSink
        {
            public uint ClothSelector;
            public uint ClothVariant;
            public uint GirlAxis;
            public uint AddedItem;
            public uint RemovedItem;
            public bool ItemsCleared;
            public uint? HairFieldOne;
            public uint? HairFieldTwo;
            public uint[] HairColor = Array.Empty<uint>();
            public uint SuntanMode;
            public uint? SuntanStrength;
            public uint CoordinateContext;
            public bool Locked;
            public uint Mp3Equip;
            public uint Mp3GirlAxis;
            public uint CoatEquip;
            public uint OuterEquip;
            public bool PresentBoxInitialized;
            public byte PresentBoxDay;
            public bool PresentBoxVisible;

            public void SetCloth(uint selector, uint variant, uint girlAxis)
            {
                ClothSelector = selector;
                ClothVariant = variant;
                GirlAxis = girlAxis;
            }

            public void Commit(uint girlAxis) { }
            public void AddItem(uint selector, uint girlAxis) => AddedItem = selector;
            public void RemoveItem(uint selector, uint girlAxis) => RemovedItem = selector;
            public void ClearItems(uint girlAxis) => ItemsCleared = true;
            public void SetHair(uint? fieldOne, uint? fieldTwo, uint girlAxis)
            {
                HairFieldOne = fieldOne;
                HairFieldTwo = fieldTwo;
            }
            public void SetHairColor(
                uint value0,
                uint value1,
                uint value2,
                uint girlAxis) =>
                HairColor = new[] { value0, value1, value2 };
            public void SetSuntan(uint mode, uint? strength, uint girlAxis)
            {
                SuntanMode = mode;
                SuntanStrength = strength;
            }
            public void Coordinate(uint context, uint girlAxis) => CoordinateContext = context;
            public void SetLockMode(uint mode, uint girlAxis) => Locked = mode != 0;
            public void SetMp3Equip(uint equip, uint girlAxis)
            {
                Mp3Equip = equip;
                Mp3GirlAxis = girlAxis;
            }
            public void SetCoatEquip(uint equip, uint girlAxis) => CoatEquip = equip;
            public void SetOuterEquip(uint equip, uint girlAxis) => OuterEquip = equip;
            public void InitializePresentBox(bool visible, uint girlAxis)
            {
                PresentBoxInitialized = true;
                PresentBoxVisible = visible;
            }
            public void InitializePresentBox(bool option, uint girlAxis, byte scriptDay)
            {
                InitializePresentBox(option, girlAxis);
                PresentBoxDay = scriptDay;
            }
            public void SetPresentBoxVisible(bool visible, uint girlAxis) => PresentBoxVisible = visible;
        }

        private sealed class RecordingAudioSink : IScenarioAudioSink
        {
            public sealed class AudioCall
            {
                public ScenarioAudioBus Bus;
                public uint Selector;
                public uint[] Arguments;
            }

            public readonly List<AudioCall> Plays = new List<AudioCall>();
            public readonly List<(ScenarioAudioBus Bus, uint[] Arguments)> Stops =
                new List<(ScenarioAudioBus Bus, uint[] Arguments)>();
            public readonly List<(ScenarioAudioBus Bus, uint[] Arguments)> Volumes =
                new List<(ScenarioAudioBus Bus, uint[] Arguments)>();
            public readonly List<uint[]> FootstepStarts = new List<uint[]>();
            public readonly List<uint[]> FootstepStops = new List<uint[]>();
            public uint[] GirlArguments = Array.Empty<uint>();
            public bool Spot;
            public bool LipSync;

            public void Play(
                ScenarioAudioBus bus, uint selector, IReadOnlyList<uint> arguments) =>
                Plays.Add(new AudioCall
                {
                    Bus = bus,
                    Selector = selector,
                    Arguments = arguments.ToArray()
                });

            public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> arguments) =>
                Stops.Add((bus, arguments.ToArray()));

            public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> arguments) =>
                Volumes.Add((bus, arguments.ToArray()));

            public void StartFootsteps(IReadOnlyList<uint> arguments) =>
                FootstepStarts.Add(arguments.ToArray());

            public void StopFootsteps(IReadOnlyList<uint> arguments) =>
                FootstepStops.Add(arguments.ToArray());

            public void SetGirlBgm(IReadOnlyList<uint> arguments) =>
                GirlArguments = arguments.ToArray();

            public void SetSpotBgm() => Spot = true;
            public void PlayEventMusic(uint selector, bool independent, uint transitionMilliseconds)
            {
                if (independent) Stop(ScenarioAudioBus.BackgroundMusic, new[] { transitionMilliseconds });
                Play(independent ? ScenarioAudioBus.SoundEffect : ScenarioAudioBus.BackgroundMusic,
                    selector, new[] { 0u, selector });
            }
            public void SetLipSync(bool enabled) => LipSync = enabled;

            public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind) =>
                new ScenarioAsyncTicket(ScenarioTicketKind.Audio, (uint)kind, $"test:{kind}");
        }

        private sealed class RecordingTouchSink : IScenarioTouchSink
        {
            public uint Icon;
            public uint Timeout;
            public uint Status;

            public void SetTouchIcon(uint iconSelector) => Icon = iconSelector;

            public ScenarioAsyncTicket CreateTouchWaitTicket(uint timeoutMilliseconds)
            {
                Timeout = timeoutMilliseconds;
                return new ScenarioAsyncTicket(
                    ScenarioTicketKind.Touch, timeoutMilliseconds, "test:touch");
            }

            public uint GetLastTouchStatus() => Status;
        }

        private sealed class RecordingScreenSink : IScenarioScreenSink
        {
            public sealed class FadeCall
            {
                public bool FadeOut;
                public uint Mode;
                public uint Duration;
            }

            public readonly List<FadeCall> Fades = new List<FadeCall>();
            public readonly List<uint> Pushed = new List<uint>();
            public int PopCount;

            public void Fade(bool fadeOut, uint mode, uint durationMilliseconds) =>
                Fades.Add(new FadeCall
                {
                    FadeOut = fadeOut,
                    Mode = mode,
                    Duration = durationMilliseconds
                });

            public void PushSubMenu(uint menuType) => Pushed.Add(menuType);

            public uint? PopSubMenu()
            {
                PopCount++;
                return Pushed.Count == 0 ? (uint?)null : Pushed[Pushed.Count - 1];
            }
        }

        private sealed class RecordingBackgroundFadeSink :
            IScenarioBackgroundSink,
            IScenarioBackgroundFadeSink
        {
            public sealed class FadeCall
            {
                public bool FadeOut;
                public uint Mode;
                public uint Duration;
            }

            public readonly List<FadeCall> Fades = new List<FadeCall>();

            public void SetBackground(uint selector, uint optionMask)
            {
            }

            public void SetBackground(
                uint selector,
                uint optionMask0,
                uint optionMask1)
            {
            }

            public void FadeBackground(
                bool fadeOut,
                uint mode,
                uint durationMilliseconds) =>
                Fades.Add(new FadeCall
                {
                    FadeOut = fadeOut,
                    Mode = mode,
                    Duration = durationMilliseconds
                });
        }
    }
}
