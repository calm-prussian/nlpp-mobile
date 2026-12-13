using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRegisteredAllWaitSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunTouchAndFreeTimeFromCommandLine()
        {
            CheckMixedFreeTimeWait();
            CheckMixedSceneTouchWait();
            Debug.Log("LOVEPLUS_TOUCH_FREETIME_REGISTERED_WAIT_OK");
        }

        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusMotionWaitSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_REGISTERED_ALLWAIT_REGRESSIONS_OK");
        }

        public static void RunRenewalKissFromCommandLine()
        {
            LovePlus.Scenario.Editor.RenewalPresentationLifecycleSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalZeroBudgetSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalSkinshipInputSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalShortKissSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalTutorialOriginalScriptSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverSkinshipHostSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverDateSkinshipSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalOrdinarySessionsSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.GenericInteractionStateSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverDateUmbrellaQuerySmokeTest.RunFromCommandLine();
            LovePlusVisibleFashionSmokeTest.RunItemMaskFromCommandLine();
            RunFromCommandLine();
        }
        public static void RunScreenFadePlayModeFromCommandLine()
        {
            var previousEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            var previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Exception failure = null;
            var stopping = false;
            EditorApplication.CallbackFunction update = null;
            void Finish(Exception error)
            {
                failure = error;
                stopping = true;
                EditorApplication.update -= update;
                EditorApplication.isPlaying = false;
            }

            void StateChanged(PlayModeStateChange state)
            {
                if (state == PlayModeStateChange.EnteredEditMode && stopping)
                {
                    EditorApplication.playModeStateChanged -= StateChanged;
                    EditorSettings.enterPlayModeOptionsEnabled = previousEnabled;
                    EditorSettings.enterPlayModeOptions = previousOptions;
                    if (failure == null) Debug.Log("LOVEPLUS_SCREEN_FADE_WAIT_PLAYMODE_OK LOVEPLUS_CAMERA_WAIT_PLAYMODE_OK LOVEPLUS_SPRITE_RELEASE_WAIT_PLAYMODE_OK");
                    else Debug.LogException(failure);
                    EditorApplication.Exit(failure == null ? 0 : 1);
                    return;
                }

                if (state != PlayModeStateChange.EnteredPlayMode) return;
                try
                {
                    var inactive = new GameObject("Fade wait host"); inactive.SetActive(false);
                    var host = inactive.AddComponent<LovePlusDemoBootstrap>();
                    var sink = inactive.AddComponent<UnityScenarioPresentationSink>();
                    var root = new GameObject("Fade wait screen");
                    var screen = root.AddComponent<UnityScenarioScreenSink>();
                    screen.Initialize(root.AddComponent<Canvas>());
                    var driver = root.AddComponent<ScenarioRuntimeDriver>();
                    Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                    Set(host, "screenPresentation", screen);
                    var mixedSpriteWait = false;
                    var barrier = new ScenarioAllPresentationBarrier(() => mixedSpriteWait ? false :
                        throw new InvalidOperationException("Scoped wait polled unrelated presentation."));
                    Set(host, "allPresentationBarrier", barrier);
                    var createDemoCommands = typeof(LovePlusDemoBootstrap).GetMethod("CreateScriptBankScenarioCommands", Private);
                    var demoCommands = (NativeCommandRegistry)createDemoCommands.Invoke(host, new object[] { null, "t028", false });
                    driver.Initialize(new ScenarioGameState(), demoCommands,
                        completionSource: new ScenarioTicketCompletionSet(screen));
                    var runtime = driver.Runtime;
                    screen.Fade(true, 0, 1000);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1))) ==
                        ScenarioRuntimeStatus.Completed && screen.IsFading, "t028's empty wait blocked on an unrelated fade.");
                    screen.ResetAtPortableBoundary();
                    Require(driver.StartScenario(ReadT028Ending()) == ScenarioRuntimeStatus.Suspended &&
                        runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u }),
                        "The original t028 ending did not wait for its registered fadeout.");
                    var completed = runtime.PendingTicket;
                    Require(screen.IsFading && !screen.IsComplete(completed), "Screen fade completed before its coroutine.");
                    var deadline = EditorApplication.timeSinceStartup + 10;
                    var mixedTimerCases = 0;
                    var mixedTimerEnd = 0.0;
                    LovePlusCameraPresentationController camera = null;
                    LovePlusEventSpritePresentationController spriteOwner = null;
                    void StartSpriteRelease()
                    {
                        var texture = new Texture2D(2, 2);
                        var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.zero);
                        var cache = (System.Collections.Generic.Dictionary<string, Sprite>)typeof(LovePlusEventSpritePresentationController)
                            .GetField("spriteCache", Private).GetValue(spriteOwner);
                        cache.Add("owned", sprite);
                        Set(spriteOwner, "currentSpriteKey", "owned");
                        var commands = LovePlusNativeCommands.CreateDefault(sink,
                            eventSprite: spriteOwner, createAllWaitTicket: () => Call(host));
                        if (mixedSpriteWait)
                            commands.Register(474, _ => ScenarioCommandResult.Completed(), replace: true);
                        driver.Initialize(new ScenarioGameState(), commands, completionSource: barrier);
                        runtime = driver.Runtime;
                        var release = LoverDateScriptSmokeTest.Call(70);
                        var wait = LoverDateScriptSmokeTest.Call(1);
                        var operations = mixedSpriteWait
                            ? new[] { LoverDateScriptSmokeTest.Call(474), release, wait }
                            : new[] { release, wait };
                        Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                            ScenarioRuntimeStatus.Suspended && spriteOwner.IsReleasePending &&
                            !barrier.IsComplete(runtime.PendingTicket), "Event sprite release skipped its owned resource destruction.");
                        deadline = EditorApplication.timeSinceStartup + 10;
                    }
                    update = () =>
                    {
                        try
                        {
                            Require(runtime.Status != ScenarioRuntimeStatus.Faulted && EditorApplication.timeSinceStartup < deadline,
                                "Screen fade did not resume through the driver: " + runtime.Error);
                            if (runtime.Status != ScenarioRuntimeStatus.Completed) return;
                            if (spriteOwner != null)
                            {
                                Require(!spriteOwner.IsReleasePending && runtime.RegisteredAsyncCommands.Count == 0,
                                    "Event sprite wait resumed before its owned resources were destroyed.");
                                if (!mixedSpriteWait)
                                {
                                    mixedSpriteWait = true;
                                    StartSpriteRelease();
                                    return;
                                }
                                Finish(null);
                                return;
                            }
                            if (camera != null)
                            {
                                Require(!camera.IsTransitioning && runtime.RegisteredAsyncCommands.Count == 0,
                                    "Camera wait resumed before its task completed.");
                                spriteOwner = root.AddComponent<LovePlusEventSpritePresentationController>();
                                var parent = new GameObject("Event sprite test root", typeof(RectTransform));
                                parent.transform.SetParent(root.transform, false);
                                spriteOwner.Initialize((RectTransform)parent.transform, new LovePlusEventSpriteDocument());
                                Set(host, "eventSpritePresentation", spriteOwner);
                                StartSpriteRelease();
                                return;
                            }
                            Require(screen.OverlayAlpha == 1f && !screen.IsComplete(completed), "Fade completed twice or before full opacity.");
                            if (mixedTimerCases == 0)
                                Debug.Log("LOVEPLUS_T028_REGISTERED_FADE_OK");
                            else
                                Require(Time.realtimeSinceStartupAsDouble >= mixedTimerEnd, "Mixed wait resumed before the timer.");
                            if (mixedTimerCases < 3)
                            {
                                var saturated = mixedTimerCases == 2;
                                var fade = mixedTimerCases == 0 ? 500u : 100u;
                                var timer = saturated ? 600_000u : mixedTimerCases == 0 ? 100u : 500u;
                                mixedTimerCases++;
                                screen.ResetAtPortableBoundary();
                                var createTimerWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredTimerWait", Private);
                                var commands = LovePlusNativeCommands.CreateDefault(sink, screen: screen,
                                    createRegisteredTimerWaitTicket: duration =>
                                        (ScenarioAsyncTicket)createTimerWait.Invoke(host, new object[] { duration }));
                                driver.Initialize(new ScenarioGameState(), commands,
                                    completionSource: new ScenarioTicketCompletionSet(screen, barrier));
                                runtime = driver.Runtime;
                                mixedTimerEnd = saturated ? 0 : Time.realtimeSinceStartupAsDouble + timer / 1000.0;
                                var operations = Enumerable.Range(0, saturated ? LovePlusNativeAsyncRegistration.Capacity : 1)
                                    .Select(_ => LoverDateScriptSmokeTest.Call(6, fade))
                                    .Append(LoverDateScriptSmokeTest.Call(5, timer)).ToArray();
                                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                                    ScenarioRuntimeStatus.Suspended, "Timer and fade did not suspend.");
                                if (saturated)
                                {
                                    Require(runtime.RegisteredAsyncCommands.Count == LovePlusNativeAsyncRegistration.Capacity &&
                                        runtime.RegisteredAsyncCommands.All(id => id == 6u) &&
                                        runtime.PendingTicket.Kind == ScenarioTicketKind.AllPresentation && screen.IsFading,
                                        "A timer that did not fit replaced the active screen fade wait.");
                                }
                                else
                                    Require(barrier.OwnsScopedWait(runtime, runtime.PendingTicket),
                                        "Timer and fade did not share a registered wait.");
                                return;
                            }
                            Debug.Log("LOVEPLUS_MIXED_TIMER_FADE_PLAYMODE_OK");
                            driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink,
                                screen: screen, createAllWaitTicket: () => Call(host)),
                                completionSource: new ScenarioTicketCompletionSet(screen));
                            runtime = driver.Runtime;
                            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                                LoverDateScriptSmokeTest.Call(7, 1000), LoverDateScriptSmokeTest.Call(1))) ==
                                ScenarioRuntimeStatus.Suspended, "Second fade did not start.");
                            var retired = runtime.PendingTicket;
                            runtime.ReportExternalFailure(new OperationCanceledException("Isolated fade owner retired"));
                            screen.ResetAtPortableBoundary();
                            Require(!screen.IsFading && !screen.IsComplete(retired), "Retired screen wait completed.");
                            camera = root.AddComponent<LovePlusCameraPresentationController>();
                            var cameraData = LovePlusCameraPresetDocument.FromJson(File.ReadAllText(
                                "resource/animations/runtime/unity_camera_presets_v1.json"));
                            camera.Initialize(root.AddComponent<Camera>(), root.transform, cameraData, 0);
                            camera.SetCamera(0);
                            Set(host, "cameraPresentation", camera);
                            Set(host, "characterRoot", inactive);
                            Set(host, "characterPresentation", inactive.AddComponent<LovePlusCharacterPresentationController>());
                            Set(host, "scenarioSessionActive", true);
                            driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, camera: camera,
                                screen: screen, createAllWaitTicket: () => Call(host)),
                                completionSource: new ScenarioTicketCompletionSet(screen, barrier));
                            runtime = driver.Runtime;
                            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                                LoverDateScriptSmokeTest.Call(6, 100), LoverDateScriptSmokeTest.Call(31, 250))) ==
                                ScenarioRuntimeStatus.Suspended && camera.IsTransitioning &&
                                runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u, 31u }) &&
                                !barrier.IsComplete(runtime.PendingTicket), "Mixed fade and real camera pan did not suspend.");
                            deadline = EditorApplication.timeSinceStartup + 10;
                        }
                        catch (Exception error) { Finish(error); }
                    };
                    EditorApplication.update += update;
                }
                catch (Exception error) { Finish(error); }
            }

            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static ScenarioObjectIr ReadT028Ending()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT") ??
                Path.Combine(root, "build", "LovePlusContentFull", "v1");
            var original = Path.Combine(root, "extracted", "partition0", "romfs", "script", "bin", "script", "t028.sbin2");
            var executable = Path.Combine(content, "scenarios", "script", "t028.scenario.json.gz");
            using var sha = SHA256.Create();
            string Digest(string path)
            {
                using var file = File.OpenRead(path);
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            }
            Require(Digest(original) == "fd2a413c1a83c62e313d7555f52572f1c78e91c3df53aa27d0623ea1511061a2" &&
                Digest(executable) == "0ed8ecc587eb1cede523977527a0042e932c799e801327601f88d2a2e18ec63b",
                "The frozen retail t028 script or its exported IR changed.");
            using var compressed = File.OpenRead(executable);
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var text = new StreamReader(gzip);
            var script = ScenarioIrDocument.FromJson(text.ReadToEnd()).RequireObject(11);
            var block = script.blocks.Single(value => value.offset == 0x48);
            var operations = block.operations.Where(value => value.source_offsets[0] >= 0x380).ToArray();
            Require(operations.Select(value => value.source_offsets[0]).SequenceEqual(new[] { 0x380, 0x390 }) &&
                operations.Select(value => value.function_id).SequenceEqual(new long[] { 6, 1 }),
                "The frozen t028 ending no longer contains the original fadeout and wait.");
            block.operations = operations;
            script.blocks = new[] { block };
            return script;
        }

        public static void RunFromCommandLine()
        {
            RunRecognitionSkipFromCommandLine();
            foreach (var native in new[] { 20, 21, 51 })
                foreach (var busy in new[] { false, true }) CheckChain(native, busy, false);
            CheckChain(20, true, true);
            CheckAbsentAudio();
            foreach (var native in new[] { 5, 20, 21, 31, 51, 751, 752, 1132 })
                foreach (var busy in new[] { false, true }) CheckSaturatedWait(native, busy);
            CheckTaskChain();
            var fixture = JObject.Parse(File.ReadAllText("tools/data/registered_allwait_native.json"));
            CheckTimer(fixture["timer"]);
            CheckFadeReturns(fixture["fade_returns"]);
            CheckIdleFadeWait(fixture["fade_waits"]);
            CheckWaitAndCameraReturns(fixture["wait_camera_returns"]);
            CheckCameraWaitOwner();
            CheckBackgroundAndSpriteWaitOwners();
            CheckMixedFadeWait(fixture["mixed_fade"]);
            CheckMixedMotionRelease(false);
            CheckMixedMotionRelease(true);
            CheckHiddenActorWait();
            CheckShowActorWait();
            CheckMixedMotionTimeWait();
            CheckDateReturnWait(fixture["date_return_waits"]);
            CheckMixedDateMapWait();
            CheckRenewalSilentSummaryWait();
            CheckMixedLplusTableWait();
            CheckMixedRenewalInterludeWait();
            CheckMixedFreeTimeWait();
            CheckMixedFoodMenuWait();
            CheckMixedFoodLoadWait();
            CheckMixedFoodKvsWait();
            CheckMixedFoodInputWait();
            CheckMixedSceneTouchWait();
            CheckMixedPhotographyWait();
            CheckMixedDateSelectionWait();
            var holder = new GameObject("Registered wait dispatch matrix QA"); holder.SetActive(false);
            try
            {
                var audio = holder.AddComponent<UnityScenarioAudioSink>(); audio.Initialize(new LovePlusAudioDocument(), null);
                foreach (var row in fixture["dispatch"])
                {
                    var ids = row["ids"].Values<uint>().ToArray();
                    var state = (int)row["state"];
                    var recognized = ScenarioRegisteredAllWait.TryCreate(ids, audio, out var ticket);
                    Require(recognized == (state == 7 || state == 8 || state == 9 || state == 10), "Special dispatch differs: " + row);
                    if (!recognized) continue;
                    if (state == 7) Require(ticket.Kind == ScenarioTicketKind.Motion && ticket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                        unchecked((short)ticket.Payload) == -1, "State7 lost the initialized model task selector.");
                    else if (state == 8) Require(ticket.Kind == ScenarioTicketKind.Motion && ticket.MotionWaitKind == ScenarioMotionWaitKind.Release, "State8 lost releasing poll.");
                    else Require(ticket.Kind == ScenarioTicketKind.Audio && ticket.Payload == (uint)(state == 9 ? ScenarioAudioWaitKind.Voice : ScenarioAudioWaitKind.SoundEffect) &&
                        audio.IsComplete(ticket) && !audio.IsComplete(ticket), "Audio special ticket changed owner or completion cardinality.");
                }
                audio.ResetAtPortableBoundary();
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
            Debug.Log("LOVEPLUS_REGISTERED_ALLWAIT_OK six actual native6 -> 20/21/51 -> cmdAllWait chains with busy/idle unrelated presentation, release clock, exact owner, rejected/stale ticket, cancellation, absent audio and14 original dispatch rows");
        }

        public static void RunActorVisibilityFromCommandLine()
        {
            CheckHiddenActorWait();
            CheckShowActorWait();
            Debug.Log("LOVEPLUS_ACTOR_VISIBILITY_WAIT_OK");
        }

        public static void RunRecognitionSkipFromCommandLine()
        {
            var holder = new GameObject("Skipped recognition QA");
            holder.SetActive(false);
            var logs = new List<string>();
            void CaptureLog(string message, string stack, LogType type)
            {
                if (type == LogType.Log && message.StartsWith("LOVEPLUS_NATIVE_RECOGNITION_SKIPPED:", StringComparison.Ordinal))
                    logs.Add(message);
            }

            Application.logMessageReceived += CaptureLog;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink);
                Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => true));
                var state = new ScenarioGameState();
                // Previous versions could leave success/word values in saved native keys.
                foreach (var native in new uint[] { 632, 649, 655, 656 })
                    state.WriteNativeValue(0xA5000000u + native * 65537u, 1);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                driver.Initialize(state, LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host)));
                var vm = driver.Runtime;
                vm.RejectGenericPortableCommands = true;
                var calls = new[]
                {
                    LoverDateScriptSmokeTest.Call(658), LoverDateScriptSmokeTest.Call(627),
                    LoverDateScriptSmokeTest.Call(630), LoverDateScriptSmokeTest.Call(631),
                    LoverDateScriptSmokeTest.Call(632), LoverDateScriptSmokeTest.Call(628),
                    LoverDateScriptSmokeTest.Call(659), LoverDateScriptSmokeTest.Call(649),
                    LoverDateScriptSmokeTest.Call(651, 20, 6, 0), LoverDateScriptSmokeTest.Call(654, 10),
                    LoverDateScriptSmokeTest.Call(652), LoverDateScriptSmokeTest.Call(655),
                    LoverDateScriptSmokeTest.Call(656), LoverDateScriptSmokeTest.Call(650)
                };
                vm.NativeCommandStarted += context =>
                {
                    if (context.Operation.function_id == 1)
                        Require(vm.RegisteredAsyncCommands.SequenceEqual(new uint[] { 658, 630, 631, 659, 649, 655, 650 }),
                            "Recognition skip changed original registration order.");
                };
                vm.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 1) return;
                    var expected = context.Operation.function_id == 656 ? 0xffu : (uint)context.Arguments.Count;
                    Require(!result.IsSuspended && result.ReturnValue == expected,
                        "Unexpected result for skipped recognition native " + context.Operation.function_id);
                };
                var program = NativeAsyncRegistrationSmokeTest.Program(calls.Append(LoverDateScriptSmokeTest.Call(1)).ToArray());
                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Completed &&
                    vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                    "Skipped recognition did not complete its registered wait: " + vm.Error);
                Require(before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Skipped recognition changed persisted state.");
                Require(logs.Count == calls.Length && calls.Select((call, index) =>
                        logs[index].Contains("id=" + call.function_id + " ")).All(matches => matches),
                    "Expected exactly one diagnostic log per skipped recognition call.");
            }
            finally
            {
                Application.logMessageReceived -= CaptureLog;
                UnityEngine.Object.DestroyImmediate(holder);
            }
            Debug.Log("LOVEPLUS_NATIVE_RECOGNITION_SKIP_PASS: 14 logged calls, immediate all-wait, and save isolation.");
        }

        private static void CheckTimer(JToken rows)
        {
            foreach (var row in rows)
            {
                var arguments = row["arguments"].Values<uint>().ToArray();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(5, arguments))) ==
                    ScenarioRuntimeStatus.Suspended, "Native5 did not yield for its timer.");
                var ticket = runtime.PendingTicket;
                var duration = (uint)(((long)row["deadline"] - 999999999L) / 1000000L);
                Require(ticket.Kind == ScenarioTicketKind.Timer && ticket.Payload == duration, "Native5 chose the wrong duration: " + row);
                Require(runtime.Resume(ticket, 999) == ScenarioRuntimeStatus.Completed &&
                    runtime.RegisteredAsyncCommands.Count == 0, "Native5 did not clear its timer slice.");
                var results = (System.Collections.Generic.Dictionary<int, uint>)typeof(ScenarioRuntime)
                    .GetField("operationResults", Private).GetValue(runtime);
                Require(results[0] == (uint)row["result"], "Native5 let the timer overwrite its arity: " + row);
            }
        }

        private static void CheckFadeReturns(JToken rows)
        {
            foreach (var row in rows)
            {
                var arguments = row["arguments"].Values<uint>().ToArray();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                uint? returned = null;
                runtime.NativeCommandExecuted += (_, result) => returned = result.ReturnValue;
                Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call((int)row["native"], arguments))) == ScenarioRuntimeStatus.Completed &&
                    returned == (uint)row["result"], "Screen fade did not return its original arity: " + row);
            }
        }

        private static void CheckWaitAndCameraReturns(JToken rows)
        {
            foreach (var row in rows)
            {
                var native = (int)row["native"];
                var arguments = row["arguments"].Values<uint>().ToArray();
                foreach (var busy in native == 1 || native == 31 ? new[] { false, true } : new[] { false })
                {
                    ScenarioRuntime runtime = null;
                    runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null,
                        createAllWaitTicket: () =>
                        {
                            if (native == 31) Require(runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 31u }),
                                "Camera wait ran before native31 was registered.");
                            return busy ? new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation) : null;
                        }));
                    var status = runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, arguments)));
                    Require(status == (busy ? ScenarioRuntimeStatus.Suspended : ScenarioRuntimeStatus.Completed),
                        "Unexpected wait or camera command state: " + row);
                    if (busy)
                        Require(runtime.Resume(runtime.PendingTicket, 999) == ScenarioRuntimeStatus.Completed, "All-wait did not resume.");
                    var results = (System.Collections.Generic.Dictionary<int, uint>)typeof(ScenarioRuntime)
                        .GetField("operationResults", Private).GetValue(runtime);
                    Require(results[0] == (uint)row["result"], "Wait or camera command lost its original arity: " + row);
                }
            }
        }

        private static void CheckCameraWaitOwner()
        {
            var holder = new GameObject("Registered camera wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var camera = holder.AddComponent<LovePlusCameraPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Camera wait polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "cameraPresentation", camera); Set(host, "allPresentationBarrier", barrier);
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host)));
                var pan = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(31, 12));
                Require(driver.StartScenario(pan) == ScenarioRuntimeStatus.Completed &&
                    driver.Runtime.RegisteredAsyncCommands.Count == 0, "Actorless pan waited for the global task.");
                Set(host, "scenarioSessionActive", true);
                Set(host, "characterRoot", holder);
                Set(host, "characterPresentation", holder.AddComponent<LovePlusCharacterPresentationController>());
                Require(driver.StartScenario(pan) == ScenarioRuntimeStatus.Suspended &&
                    !barrier.IsComplete(driver.Runtime.PendingTicket), "Pan skipped the missing camera task.");
                var retired = driver.Runtime.PendingTicket;
                driver.Runtime.ReportExternalFailure(new OperationCanceledException("Isolated camera owner retired"));
                Require(!barrier.IsComplete(retired), "Retired camera wait completed.");

                Set(host, "scenarioSessionActive", false);
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(27, 1), LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                    "Actorless move skipped the global camera task.");
                var current = driver.Runtime.PendingTicket;
                camera.Initialize(holder.AddComponent<Camera>(), holder.transform, new LovePlusCameraPresetDocument(), 0);
                Require(barrier.IsComplete(current) && !barrier.IsComplete(current) &&
                    driver.ResumePending() == ScenarioRuntimeStatus.Completed, "Camera readiness did not resume exactly once.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckIdleFadeWait(JToken rows)
        {
            var holder = new GameObject("Screen fade wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var screen = holder.AddComponent<UnityScenarioScreenSink>();
                screen.Initialize(holder.AddComponent<Canvas>());
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Fade-only wait polled unrelated presentation.")));
                foreach (var row in rows.Where(row => (int)row["after"] == 3))
                {
                    var screenPresent = row["busy"].Type != JTokenType.Null;
                    var owner = screenPresent ? screen : null;
                    Set(host, "screenPresentation", owner);
                    driver.Initialize(new ScenarioGameState(),
                        LovePlusNativeCommands.CreateDefault(sink, screen: owner, createAllWaitTicket: () => Call(host)));
                    var ids = row["ids"].Values<int>().ToArray();
                    var operations = ids.Select(id => LoverDateScriptSmokeTest.Call(id, 1))
                        .Append(LoverDateScriptSmokeTest.Call(1)).ToArray();
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Fade-only wait retained a completed or absent screen.");
                    if (screenPresent)
                        Require(screen.OverlayAlpha == (ids.Last() == 6 ? 1f : 0f), "Fade command failed to reach the real screen.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckBackgroundAndSpriteWaitOwners()
        {
            var holder = new GameObject("Background and event sprite wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var sprite = holder.AddComponent<LovePlusEventSpritePresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Background or sprite wait polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "eventSpritePresentation", sprite);
                Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host)));
                var process = new LovePlusLoverScriptProcessState();
                driver.Runtime.LoverScriptProcess = process;
                Set(sprite, "nativeProcess", process);
                var phase = typeof(LovePlusEventSpritePresentationController).GetField(
                    "nativePhase", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var native in new[] { 55, 69 })
                {
                    Set(dynamicBackground, "loading", true);
                    phase.SetValue(sprite, Enum.ToObject(phase.FieldType, 3));
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(native, 1, 0), LoverDateScriptSmokeTest.Call(1))) ==
                        ScenarioRuntimeStatus.Suspended, "Registered source did not wait.");
                    var ticket = driver.Runtime.PendingTicket;
                    Require(!barrier.IsComplete(ticket), "Registered source completed while it was loading.");
                    if (native == 55) Set(dynamicBackground, "loading", false);
                    else phase.SetValue(sprite, Enum.ToObject(phase.FieldType, 5));
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                        "Registered source waited on an unrelated active load.");
                }
                var immediateCommands = new[] { 259, 357, 631, 805, 806, 807, 808, 929, 931, 934, 959, 973, 1014, 1036, 1082, 1109, 1126, 1135, 1137, 1139 };
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                foreach (var id in immediateCommands)
                    commands.Register((uint)id, _ => ScenarioCommandResult.Completed(), replace: true);
                driver.Initialize(new ScenarioGameState(), commands);
                Set(dynamicBackground, "loading", true);
                var motions = 0;
                sink.MotionCommandRequested += (selector, queued, _) =>
                {
                    Require(selector == 532 && !queued, "942 lost its immediate motion dispatch.");
                    motions++;
                };
                foreach (var id in immediateCommands)
                {
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(id), LoverDateScriptSmokeTest.Call(1))) ==
                        ScenarioRuntimeStatus.Completed && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        $"Immediate registration {id} waited on unrelated presentation.");
                }
                Set(sprite, "loading", true);
                var operations = immediateCommands.Select(id => LoverDateScriptSmokeTest.Call(id))
                    .Append(LoverDateScriptSmokeTest.Call(55, 0))
                    .Append(LoverDateScriptSmokeTest.Call(942, 532))
                    .Append(LoverDateScriptSmokeTest.Call(1)).ToArray();
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                    ScenarioRuntimeStatus.Suspended, "Immediate registrations skipped their pending background.");
                var mediaWait = driver.Runtime.PendingTicket;
                Require(!barrier.IsComplete(mediaWait), "The background completed too early.");
                Set(dynamicBackground, "loading", false);
                Require(barrier.IsComplete(mediaWait) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                    driver.Runtime.RegisteredAsyncCommands.Count == 0 && motions == 1,
                    "An immediate registration delayed completion or replayed the motion.");
                CheckLegacyCountWindowWait(host, sink, driver, dynamicBackground, barrier);
                CheckLegacyInteractionWait(host, driver, dynamicBackground, barrier);
                CheckAbsentTravelStaffRollWait(driver, dynamicBackground, barrier);
                CheckAllowanceNoticeWait(host, sink, driver, dynamicBackground, barrier);
                CheckBackgroundOffsetWait(host, sink, driver, background, dynamicBackground, barrier);
                CheckCostumeWait(host, sink, driver, dynamicBackground, barrier);
                CheckShopWait(host, sink, driver, dynamicBackground, barrier);
                CheckTelephoneSelectorWait(host, sink, driver, dynamicBackground, barrier);
                Debug.Log("LOVEPLUS_MOTION_942_MIXED_WAIT_OK LOVEPLUS_MENU_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckLegacyCountWindowWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            using var assets = new LovePlusRenewalResourceAssets();
            var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
            commands.Register(1042, _ => ScenarioCommandResult.Completed(1), replace: true);
            driver.Initialize(new ScenarioGameState(), commands);
            var countWindow = LoverDateScriptSmokeTest.Call(1042, 1);
            var allWait = LoverDateScriptSmokeTest.Call(1);
            var program = NativeAsyncRegistrationSmokeTest.Program(countWindow, allWait);
            Set(host, "renewalDateResources", assets);
            Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Completed,
                "A count-window wait with no matching interaction owner completes.");

            Set(host, "legacyDateRuntime", driver.Runtime);
            Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                "An active count-window owner waits for its three resource groups.");
            var ticket = driver.Runtime.PendingTicket;
            foreach (var group in new[] { 6, 8 })
            {
                assets.LoadEffectGroup(group);
                Require(!barrier.IsComplete(ticket), "A partial set of count-window groups is still pending.");
            }
            assets.LoadEffectGroup(7);
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "Count-window groups complete without polling unrelated presentation.");

            Set(background, "loading", true);
            assets.ReleaseEffectGroup(8);
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                countWindow, LoverDateScriptSmokeTest.Call(55, 0), allWait)) == ScenarioRuntimeStatus.Suspended,
                "Count-window and background can both register on the same wait.");
            ticket = driver.Runtime.PendingTicket;
            assets.LoadEffectGroup(8);
            Require(!barrier.IsComplete(ticket), "Ready count-window resources cannot skip the registered background.");
            Set(background, "loading", false);
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "The mixed wait finishes when both registered owners are ready.");

            assets.ReleaseEffectGroup(6);
            Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                "A new wait sees the group's actual release.");
            ticket = driver.Runtime.PendingTicket;
            Set(host, "legacyDateRuntime", null);
            Set(host, "renewalDateResources", null);
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "A retired count-window owner cannot keep the runtime waiting.");

            using var scheduledAssets = new LovePlusRenewalResourceAssets();
            assets.LoadEffectGroup(6);
            Set(host, "renewalDateResources", assets);
            Set(host, "scheduledLegacyRuntime", driver.Runtime);
            Set(host, "scheduledRenewalResources", scheduledAssets);
            Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                "A scheduled wait cannot borrow the ready date resources.");
            ticket = driver.Runtime.PendingTicket;
            foreach (var group in new[] { 6, 8, 7 }) scheduledAssets.LoadEffectGroup(group);
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "The scheduled wait completes with its own groups.");
            Set(host, "renewalDateResources", null);
            Set(host, "scheduledLegacyRuntime", null);
            Set(host, "scheduledRenewalResources", null);
            Debug.Log("LOVEPLUS_LEGACY_COUNT_WINDOW_MIXED_WAIT_OK");
        }

        private static void CheckRenewalSilentSummaryWait()
        {
            var item = new GameObject("Renewal summary wait test");
            item.SetActive(false);
            try
            {
                var bootstrap = item.AddComponent<LovePlusDemoBootstrap>();
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                using var host = new LovePlusLoverSkinshipHost(new ScenarioGameState(), progression.LoverMode, () => 483, _ => { });
                host.ConfigureInterludeEventKind(() => 0);
                Set(bootstrap, "loverRenewalHost", host);
                Set(bootstrap, "scenarioPresentation", item.AddComponent<UnityScenarioPresentationSink>());
                Set(bootstrap, "renewalInterludeCommand", 1158u);
                Set(bootstrap, "renewalResponseDeadline", double.PositiveInfinity);
                var method = typeof(LovePlusDemoBootstrap).GetMethod("PresentNativeKissInterlude", Private);
                var routine = (System.Collections.IEnumerator)method.Invoke(bootstrap, new object[] { 1158, 0, 0 });
                for (var i = 0; i < 5; i++)
                    Require(routine.MoveNext(), "A summary with no voice skipped the preceding timer.");
                Set(bootstrap, "renewalResponseDeadline", double.NegativeInfinity);
                Set(bootstrap, "loverRenewalVoiceLoading", true);
                Require(routine.MoveNext() && routine.MoveNext(), "The summary skipped the previous voice.");
                Set(bootstrap, "loverRenewalVoiceLoading", false);
                Require(routine.MoveNext() && !routine.MoveNext(),
                    "An expired shared timer must release on the next native phase after voice retires.");
                Debug.Log("LOVEPLUS_RENEWAL_SILENT_SUMMARY_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(item); }
        }

        private static void CheckLegacyInteractionWait(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            var progression = new LovePlusProgressionState();
            var lover = progression.LoverMode;
            lover.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            lover.SetLegacyRelationship40(0);
            var game = new ScenarioGameState();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
            var resourceHost = new LegacySkinshipSessionSmokeTest.ResourceHost();
            var presenter = new LegacySkinshipSessionSmokeTest.Host();
            using var resources = new LovePlusLegacySkinshipResources(resourceHost);
            resources.CommitCharacter(0, (uint)lover.CharacterType.Value);
            var voice = new LovePlusRenewalSsbResource(resourceHost);
            voice.Request(0, (uint)lover.CharacterType.Value);
            using var session = new LovePlusLegacySkinshipSession(lover, resources, new LovePlusLegacySkinshipPoints(),
                presenter, n => game.NextRandom(n), () => false, () => 0, (flag, value) => { }, () => voice);
            session.BindKissOwner(game, presenter, () => 0, _ => { }, () => -1, () => { }, () => { }, () => false, () => { });
            session.BindRegisteredWaits();
            var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () => Call(host));
            driver.Initialize(game, commands);
            var runtime = driver.Runtime;
            session.Configure(commands, runtime);
            session.ConfigureKiss(commands);
            Set(host, "legacyDateSkinship", session);
            Set(host, "legacyDateRuntime", runtime);

            var allWait = LoverDateScriptSmokeTest.Call(1);
            var backgroundLoad = LoverDateScriptSmokeTest.Call(55, 0);
            Set(background, "loading", true);
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(242), backgroundLoad, allWait)) == ScenarioRuntimeStatus.Suspended,
                "D5 startup did not join its background wait.");
            var ticket = runtime.PendingTicket;
            Require(barrier.OwnsScopedWait(runtime, ticket) && session.PendingTicket?.Payload == 242 &&
                !barrier.IsComplete(ticket), "D5 started before its resources were ready.");
            presenter.Ready = true;
            for (var frame = 0; frame < 3; frame++) session.Tick();
            Require(presenter.Begins == 1 && !barrier.IsComplete(ticket), "D5 readiness released a pending background.");
            Set(background, "loading", false);
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "D5 startup failed to finish its registered wait.");

            Set(background, "loading", true);
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                backgroundLoad, LoverDateScriptSmokeTest.Call(243), allWait)) == ScenarioRuntimeStatus.Suspended,
                "D5 continuation did not enter the common wait.");
            ticket = runtime.PendingTicket;
            Set(background, "loading", false);
            Require(barrier.OwnsScopedWait(runtime, ticket) && !barrier.IsComplete(ticket),
                "D5 continuation completed without its reaction.");
            presenter.Sample(true, true, 5, 100, 100);
            presenter.Milliseconds += 50;
            presenter.Sample(false, false, 5, 100, 100);
            session.Tick();
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "D5 continued only after an unrelated presentation became idle.");

            var model = LoverDateScriptSmokeTest.Call(50, 522);
            var kiss = LoverDateScriptSmokeTest.Call(239);
            var mood = LoverDateScriptSmokeTest.Call(255, 255);
            session.Points.ResetAfterKiss();
            Set(background, "loading", true);
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(kiss, model,
                mood, mood, mood, backgroundLoad, allWait)) == ScenarioRuntimeStatus.Suspended &&
                runtime.PendingTicket?.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 239, 50 }),
                "239 blocked the original 50 model ticket.");
            for (var frame = 0; frame < 5; frame++) session.Tick();
            Require(!session.KissActive && session.PendingTicket == null && session.Points.Reserve == 0,
                "D6 started or applied mood before the model wait completed.");
            Require(driver.ResumePending() == ScenarioRuntimeStatus.Suspended &&
                session.Points.Reserve == 511 && session.PendingTicket?.Payload == 239,
                "D6 did not apply all three native255 updates before starting.");
            ticket = runtime.PendingTicket;
            Set(background, "loading", false);
            Require(barrier.OwnsScopedWait(runtime, ticket) && !barrier.IsComplete(ticket),
                "D6 startup skipped the scene and input gate after the model wait.");
            for (var frame = 0; frame < 4; frame++) session.Tick();
            Require(session.KissPhase == 1 && session.KissTarget == 5 && presenter.Begins == 2 &&
                barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "D6 startup did not consume the model-first route's shared points.");

            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1041),
                LoverDateScriptSmokeTest.Call(260), allWait)) == ScenarioRuntimeStatus.Suspended,
                "D6 continuation did not wait for its actual phase.");
            ticket = runtime.PendingTicket;
            Require(barrier.OwnsScopedWait(runtime, ticket) && !barrier.IsComplete(ticket), "D6 continued before its reaction.");
            presenter.Milliseconds += 60001;
            session.Tick();
            Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "D6 continuation did not release after its timeout.");

            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(kiss, model, backgroundLoad, allWait)) ==
                ScenarioRuntimeStatus.Suspended, "Queued D6 cancellation did not reach its model wait.");
            session.End();
            Require(driver.ResumePending() == ScenarioRuntimeStatus.Completed && !session.Active && session.PendingTicket == null,
                "A retired D6 startup was resurrected by the old model continuation.");
            Set(host, "legacyDateSkinship", null);
            Set(host, "legacyDateRuntime", null);
            Debug.Log("LOVEPLUS_LEGACY_INTERACTION_REGISTERED_WAIT_OK");
        }

        private static void CheckAbsentTravelStaffRollWait(ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, ScenarioAllPresentationBarrier barrier)
        {
            Set(background, "loading", true);
            var staffWait = LoverDateScriptSmokeTest.Call(1132, 7, 9);
            var standalone = NativeAsyncRegistrationSmokeTest.Program(staffWait);
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            standalone.blocks[0].state_out.accumulator = result;
            standalone.blocks[0].terminator.value = result;
            Require(driver.StartScenario(standalone) == ScenarioRuntimeStatus.Completed && driver.Runtime.ReturnValue == 2 &&
                driver.Runtime.RegisteredAsyncCommands.Count == 0,
                "An absent travel staff roll waited on an unrelated background or left its registration behind.");

            var mixed = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(55, 0),
                LoverDateScriptSmokeTest.Call(1132, 7, 9));
            result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 1 };
            mixed.blocks[0].state_out.accumulator = result;
            mixed.blocks[0].terminator.value = result;
            Require(driver.StartScenario(mixed) == ScenarioRuntimeStatus.Suspended &&
                driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, 1132 }),
                "The travel staff roll wait skipped the registered background.");
            var ticket = driver.Runtime.PendingTicket;
            Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                "The travel staff roll wait finished while its background was loading.");
            Set(background, "loading", false);
            Require(barrier.IsComplete(ticket) && driver.ResumePending(999) == ScenarioRuntimeStatus.Completed &&
                driver.Runtime.ReturnValue == 2 && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                "The travel staff roll wait lost its arity or retained a consumed registration.");
            Debug.Log("LOVEPLUS_TRAVEL_STAFF_ROLL_ABSENT_WAIT_OK");
        }

        private static void CheckAllowanceNoticeWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
            var dismiss = typeof(LovePlusDemoBootstrap).GetMethod("TryDismissLoverAllowanceNotice", Private);
            var state = new ScenarioGameState();
            driver.Initialize(state, commands);
            ScenarioAsyncTicket notice = null;
            commands.Register(1022, context =>
            {
                notice = new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue, 1022);
                Set(host, "loverAllowanceNoticeRuntime", context.Runtime);
                Set(host, "loverAllowanceNoticeTicket", notice);
                return ScenarioCommandResult.Completed();
            }, replace: true);

            foreach (var noticeFirst in new[] { false, true })
            {
                state.WriteGlobal(0, 77);
                Set(background, "loading", true);
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(55, 0),
                    LoverDateScriptSmokeTest.Call(1022), LoverDateScriptSmokeTest.Call(1));
                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                    "Monthly allowance did not suspend on its mixed registration.");
                var ticket = driver.Runtime.PendingTicket;
                Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                    "Monthly allowance did not share the registered wait.");

                if (noticeFirst)
                {
                    Require((bool)dismiss.Invoke(host, null) && state.ReadGlobal(0) == 1 &&
                        driver.Runtime.PendingTicket == ticket && !barrier.IsComplete(ticket),
                        "Acknowledging the notice did not publish once while preserving the background wait.");
                    Require(!(bool)dismiss.Invoke(host, null), "A retired monthly notice accepted a second confirmation.");
                    Set(background, "loading", false);
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                        "Background completion did not resume the monthly allowance.");
                }
                else
                {
                    Set(background, "loading", false);
                    Require(!barrier.IsComplete(ticket) && state.ReadGlobal(0) == 77,
                        "The background completed the monthly allowance before confirmation.");
                    Require((bool)dismiss.Invoke(host, null) && driver.Runtime.Status == ScenarioRuntimeStatus.Completed,
                        "The acknowledged monthly allowance did not resume.");
                }
                Require(state.ReadGlobal(0) == 1 && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                    "The monthly allowance did not retain its result or clear its registration.");
            }
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(1022), LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended &&
                driver.Runtime.PendingTicket == notice && (bool)dismiss.Invoke(host, null) &&
                driver.Runtime.Status == ScenarioRuntimeStatus.Completed, "The standalone monthly notice regressed.");
            Debug.Log("LOVEPLUS_ALLOWANCE_NOTICE_MIXED_WAIT_OK");
        }

        private static void CheckBackgroundOffsetWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusBackgroundPresentationController background,
            LovePlusDynamicBackgroundPresentationController dynamicBackground, ScenarioAllPresentationBarrier barrier)
        {
            var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, createAllWaitTicket: () => Call(host));
            commands.Register(55, _ => ScenarioCommandResult.Completed(), replace: true);
            driver.Initialize(new ScenarioGameState(), commands);
            foreach (var slideFirst in new[] { false, true })
            {
                background.SetBackgroundOffset(0, 0);
                background.AdvanceBackgroundOffset(0);
                Set(dynamicBackground, "loading", true);
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(1160, 700, 2),
                    LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                    "A real slide did not suspend the original cmdAllWait.");
                var ticket = driver.Runtime.PendingTicket;
                background.AdvanceBackgroundOffset(699_000_000);
                Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                    "The slide completed before reaching its requested duration.");
                if (slideFirst) background.AdvanceBackgroundOffset(1_000_000);
                else Set(dynamicBackground, "loading", false);
                Require(!barrier.IsComplete(ticket), "The mixed wait skipped its remaining owner.");
                Set(dynamicBackground, "loading", false);
                if (!slideFirst) background.AdvanceBackgroundOffset(1_000_000);
                Require(background.BackgroundOffsetAmount == -1 && !background.IsBackgroundOffsetPending &&
                    barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                    "The slide did not resume at the exact completion boundary.");
            }
            Debug.Log("LOVEPLUS_BACKGROUND_SLIDE_MIXED_WAIT_OK");
        }

        private static void CheckCostumeWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredCostumeWait", Private);
            foreach (var timerFirst in new[] { false, true })
            {
                var game = new ScenarioGameState();
                new LovePlusLoverStatisticsState(game).InitializeNewSave();
                ulong now = 0;
                using var timer = new LovePlusCosplayTimerSession(game, () => now);
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                timer.Configure(commands);
                timer.BindRegisteredWait(owner => (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                driver.Initialize(game, commands);
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(55, 0),
                    LoverDateScriptSmokeTest.Call(364), LoverDateScriptSmokeTest.Call(369, 7, 4, 1));
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 2 };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                Set(background, "loading", true);
                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended &&
                    driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, 369 }),
                    "Costume selection lost its original wait registration.");
                var ticket = driver.Runtime.PendingTicket;
                now = 3_000_000_000;
                timer.Advance();
                Require(timer.Waiting && timer.PendingTicket == null && barrier.OwnsScopedWait(driver.Runtime, ticket) &&
                    !barrier.IsComplete(ticket), "The costume wait finished at the exact three-second boundary.");
                if (timerFirst) { now += 1_000_000; timer.Advance(); }
                else Set(background, "loading", false);
                Require(!barrier.IsComplete(ticket), "Costume wait skipped its remaining task.");
                if (!timerFirst) { now += 1_000_000; timer.Advance(); }
                Set(background, "loading", false);
                Require(timer.Reaction >= 1 && barrier.IsComplete(ticket) &&
                    driver.ResumePending(999) == ScenarioRuntimeStatus.Completed && driver.Runtime.ReturnValue == 3 &&
                    driver.Runtime.RegisteredAsyncCommands.Count == 0, "Costume wait lost its reaction, arity or slice boundary.");
            }
            Debug.Log("LOVEPLUS_COSTUME_MIXED_WAIT_OK");
        }

        private static void CheckShopWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredShopWait", Private);
            foreach (var shopFirst in new[] { false, true })
            foreach (var cancel in new[] { false, true })
            {
                var game = new ScenarioGameState();
                LovePlusLoverSharedStock.InitializeNewPlayer(game);
                var inventory = LovePlusLoverItemInventory.CreateNew();
                var balance = 5000;
                var opened = false;
                var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25, 12, 0, 0),
                    0, _ => 3, 20, 1, price => { balance -= price; return true; }, _ => opened = true,
                    new LovePlusLoverSharedStock(game, inventory));
                shop.BindRegisteredWait(owner => (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                LovePlusLoverShopSession.Register(commands);
                driver.Initialize(game, commands);
                LovePlusLoverShopSession.Attach(driver.Runtime, shop);
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(55, 0),
                    LoverDateScriptSmokeTest.Call(908, 7, 4, 0), LoverDateScriptSmokeTest.Call(910),
                    LoverDateScriptSmokeTest.Call(909));
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 1 };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                uint item = uint.MaxValue, category = 0;
                driver.Runtime.NativeCommandExecuted += (context, command) =>
                {
                    if (context.Operation.function_id == 910) item = command.ReturnValue;
                    if (context.Operation.function_id == 909) category = command.ReturnValue;
                };
                Set(background, "loading", true);
                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended && opened &&
                    driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, 908 }),
                    "The shop did not open in its original registration slice.");
                var ticket = driver.Runtime.PendingTicket;
                Require(ticket != shop.Ticket && shop.Ticket?.Kind == ScenarioTicketKind.Platform && shop.OwnsProcess(driver.Runtime) &&
                    barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                    "The visible shop has no active registered wait.");
                var expected = shop.Offers[0];
                var expectedBalance = cancel ? balance : balance - shop.Price(0);
                void FinishShop()
                {
                    if (cancel) shop.Cancel();
                    else Require(shop.Purchase(0) && !shop.Purchase(0), "The shop purchase was lost or applied twice.");
                }
                if (shopFirst) FinishShop();
                else Set(background, "loading", false);
                Require(!barrier.IsComplete(ticket), "Shop wait skipped its remaining task.");
                if (!shopFirst) FinishShop();
                Set(background, "loading", false);
                Require(!shop.IsPending && barrier.IsComplete(ticket) &&
                    driver.ResumePending(999) == ScenarioRuntimeStatus.Completed && driver.Runtime.ReturnValue == 3 &&
                    item == (cancel ? uint.MaxValue : (uint)expected.ItemId) && category == (cancel ? 0u : (uint)expected.Category) &&
                    balance == expectedBalance, "Shop wait conflated arity, result or payment.");
            }
            Debug.Log("LOVEPLUS_SHOP_MIXED_WAIT_OK");
        }

        private static void CheckTelephoneSelectorWait(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier)
        {
            var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private).FieldType;
            Set(host, "activePlayMode", Enum.Parse(mode, "LoverTelephone"));
            foreach (var id in new uint[] { 122, 124, 125, 898 })
            foreach (var selectorFirst in new[] { false, true })
            {
                var reachedWait = false;
                var page = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, id);
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () =>
                {
                    Require(driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, id }),
                        "The telephone selector launch ended the original registration slice.");
                    reachedWait = true;
                    return Call(host);
                });
                commands.Register(id, _ =>
                {
                    Set(host, "loverInvitationSelectorTicket", page);
                    return ScenarioCommandResult.Completed(1);
                }, replace: true);
                driver.Initialize(new ScenarioGameState(), commands);
                Set(host, "loverTelephoneTextRuntime", driver.Runtime);
                Set(background, "loading", true);
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call((int)id, 1),
                    LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended && reachedWait,
                    "The phone script did not reach its registered selector wait.");
                var ticket = driver.Runtime.PendingTicket;
                Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                    "The phone script did not wait for its registered owners.");
                void CloseSelector()
                {
                    if (id == 125) Set(host, "loverInvitationRetiringMapTicket", page);
                    Set(host, "loverInvitationSelectorTicket", null);
                }
                if (selectorFirst) CloseSelector();
                else Set(background, "loading", false);
                Require(!barrier.IsComplete(ticket), "One owner released the telephone wait before the other finished.");
                if (!selectorFirst) CloseSelector();
                Set(background, "loading", false);
                if (id == 125 && !selectorFirst)
                    Require(!barrier.IsComplete(ticket), "The read-only map skipped its retirement poll.");
                Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                    "The telephone wait did not finish after both owners completed.");
            }
            var noPageCommands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
            var selectorIds = new uint[] { 122, 124, 125, 126, 898 };
            foreach (var id in selectorIds)
                noPageCommands.Register(id, _ => ScenarioCommandResult.Completed(1), replace: true);
            driver.Initialize(new ScenarioGameState(), noPageCommands);
            Set(host, "loverTelephoneTextRuntime", driver.Runtime);
            Set(background, "loading", true);
            foreach (var id in selectorIds)
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call((int)id, 1), LoverDateScriptSmokeTest.Call(1))) ==
                    ScenarioRuntimeStatus.Completed && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                    "A retired telephone selector waited for an unregistered presentation: " + id);

            Set(host, "loverInvitationRetiringMapTicket", new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 125));
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(125, 1), LoverDateScriptSmokeTest.Call(1))) ==
                ScenarioRuntimeStatus.Suspended,
                "A confirmation closed before state6 skipped its retirement poll.");
            var mapWait = driver.Runtime.PendingTicket;
            Require(barrier.OwnsScopedWait(driver.Runtime, mapWait) && barrier.IsComplete(mapWait) &&
                driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "A retired map waited more than one poll or consulted unrelated presentation.");

            var timePage = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 126);
            noPageCommands.Register(126, _ =>
            {
                Set(host, "loverInvitationSelectorTicket", timePage);
                return ScenarioCommandResult.Completed(1);
            }, replace: true);
            Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(122, 1), LoverDateScriptSmokeTest.Call(126, 1),
                LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                "A completed date selector masked the current time picker.");
            var mixedTimeWait = driver.Runtime.PendingTicket;
            Require(barrier.OwnsScopedWait(driver.Runtime, mixedTimeWait) && !barrier.IsComplete(mixedTimeWait),
                "A pending time picker completed without input.");
            Set(host, "loverTelephoneTextRuntime", null);
            Require(barrier.IsComplete(mixedTimeWait) && driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                "A retired telephone VM retained a selector wait.");
            Set(host, "loverInvitationSelectorTicket", null);
            Set(background, "loading", false);
            Debug.Log("LOVEPLUS_TELEPHONE_SELECTOR_MIXED_WAIT_OK");
        }

        private static void CheckMixedFadeWait(JToken rows)
        {
            var holder = new GameObject("Mixed fade wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var screen = holder.AddComponent<UnityScenarioScreenSink>();
                screen.Initialize(holder.AddComponent<Canvas>());
                var audio = holder.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(new LovePlusAudioDocument(), null);
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "screenPresentation", screen); Set(host, "audioPresentation", audio);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Mixed fade polled unrelated presentation.")));
                foreach (var row in rows)
                {
                    var ids = row["ids"].Values<uint>().ToArray();
                    var native = (int)row["native"];
                    driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink,
                        audio: audio, screen: screen, createAllWaitTicket: () =>
                        {
                            Require(driver.Runtime.RegisteredAsyncCommands.SequenceEqual(ids),
                                "Mixed fade lost its original registration sequence.");
                            return Call(host);
                        }));
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(6, 1), LoverDateScriptSmokeTest.Call(native),
                        LoverDateScriptSmokeTest.Call(7, 1), LoverDateScriptSmokeTest.Call(1))) ==
                        ScenarioRuntimeStatus.Suspended, "Initial specialized wait was bypassed.");
                    var first = driver.Runtime.PendingTicket;
                    Require(native == 50 ? first.MotionWaitKind == ScenarioMotionWaitKind.ModelTask : audio.IsComplete(first),
                        "Initial specialized wait selected the wrong completion owner.");
                    Require(driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0 && screen.OverlayAlpha == 0f,
                        "Mixed fade did not finish and clear its original registration slice: " + driver.Runtime.Error);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedMotionRelease(bool hasUnadaptedWait)
        {
            var holder = new GameObject("Mixed motion release QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                using var session = new LovePlusExternalModelCommandSession(holder.transform, holder.AddComponent<LovePlusCharacterAvatarController>());
                var barrier = new ScenarioAllPresentationBarrier(
                    () => hasUnadaptedWait ? dynamicBackground.IsLoading :
                        throw new InvalidOperationException("Mixed release polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "scenarioSessionActive", true); Set(host, "scenarioFashionSession", session);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                Set(dynamicBackground, "loading", true);
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                if (hasUnadaptedWait)
                    commands.Register(474, _ => ScenarioCommandResult.Completed(), replace: true);
                driver.Initialize(new ScenarioGameState(), commands);
                var firstNative = hasUnadaptedWait ? 474 : 55;
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(firstNative, 0), LoverDateScriptSmokeTest.Call(51),
                    LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(1))) ==
                    ScenarioRuntimeStatus.Suspended, "Initial native51 did not suspend.");
                var owner = new LovePlusNativeMotionOwnerState(3, _ => 1, 2);
                Set(session, "active", true); Set(session, "bodyOwner", owner);
                Set(session, "motionManager", new LovePlusNativeMotionManagerState());
                Require(driver.ResumePending() == ScenarioRuntimeStatus.Suspended && !owner.Release,
                    "Mixed release bypassed the missing native wrapper.");
                var ticket = driver.Runtime.PendingTicket;
                Set(session, "loaded", LovePlusMotionWaitSmokeTest.ReleaseFixture(holder));
                try
                {
                    Require(!barrier.IsComplete(ticket) && owner.Release,
                        "Earlier busy background prevented the registered motion release.");
                    for (var i = 0; !owner.Complete && i < 30; i++) owner.Tick(50);
                    Require(owner.Complete && !barrier.IsComplete(ticket), "Mixed wait bypassed the remaining background.");
                    Set(dynamicBackground, "loading", false);
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Mixed motion wait failed to clear its slice.");
                }
                finally { Set(session, "loaded", null); }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckHiddenActorWait()
        {
            var holder = new GameObject("Hidden actor wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Hide-only wait polled unrelated presentation.")));
                var hideCalls = 0;
                sink.CharacterVisibleRequested += (visible, arguments) =>
                {
                    Require(!visible, "Native34 showed its actor.");
                    hideCalls++;
                };
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host)));
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(34))) ==
                    ScenarioRuntimeStatus.Completed && hideCalls == 1 && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                    "Native34 did not finish its own immediately-ready slice.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private sealed class ShowActorResources : LovePlusLegacySkinshipResources.IHost
        {
            private readonly System.Collections.Generic.Dictionary<uint, Action<byte[]>> callbacks =
                new System.Collections.Generic.Dictionary<uint, Action<byte[]>>();
            public void Request(uint resource, Action<byte[]> completed) => callbacks[resource] = completed;
            public void Release(uint resource) { }
            public void Deliver(uint resource, string file) =>
                callbacks[resource](File.ReadAllBytes("extracted/partition0/romfs/Image/" + file));
            public void DeliverAll()
            {
                Deliver(0x0fee0001, "Package_04069/atsj_judge.ssb");
                Deliver(0x0ff00001, "Package_04071/atsm_motion_0.ssb");
                Deliver(0x0fef0001, "Package_04070/atsr_tkn.ssb");
            }
        }

        private static void CheckShowActorWait()
        {
            var holder = new GameObject("Show actor wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var character = holder.AddComponent<LovePlusCharacterPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Show actor wait polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "characterRoot", holder); Set(host, "characterPresentation", character);
                Set(host, "scenarioSessionActive", true); Set(host, "allPresentationBarrier", barrier);
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                driver.Initialize(new ScenarioGameState(), commands);
                var source = new ShowActorResources();
                using var resources = new LovePlusLegacySkinshipResources(source);
                resources.Bind(driver.Runtime, commands, _ => 1);
                var boxCalls = 0;
                commands.Register(49, _ => { boxCalls++; return ScenarioCommandResult.Completed(2); }, replace: true);
                var process = new LovePlusLoverScriptProcessState();
                driver.Runtime.LoverScriptProcess = process;
                var program = NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(33, 0), LoverDateScriptSmokeTest.Call(49, 0, 0));
                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended && resources.Pending &&
                    boxCalls == 0 && process.StudioGirl == 0 &&
                    driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 33u }),
                    "Native33 failed to wait before a following 49 without cmdAllWait.");
                var ticket = driver.Runtime.PendingTicket;
                source.DeliverAll();
                Require(resources.SceneReady && !barrier.IsComplete(ticket), "Ready banks bypassed the missing model.");
                character.Initialize(holder.AddComponent<Animation>(), Array.Empty<AnimationClip>());
                Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed && boxCalls == 1,
                    "A bound model and ready banks failed to resume.");

                var fallbackBusy = true;
                barrier = new ScenarioAllPresentationBarrier(() => fallbackBusy);
                Set(host, "allPresentationBarrier", barrier);
                commands.Register(124, _ => ScenarioCommandResult.Completed(), replace: true);
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(124), LoverDateScriptSmokeTest.Call(33, 0),
                    LoverDateScriptSmokeTest.Call(49, 0, 0))) == ScenarioRuntimeStatus.Suspended && boxCalls == 1,
                    "Mixed show wait bypassed the resource request.");
                ticket = driver.Runtime.PendingTicket;
                source.DeliverAll();
                Require(!barrier.IsComplete(ticket), "Mixed show wait bypassed the remaining generic presentation.");
                fallbackBusy = false;
                Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed && boxCalls == 2,
                    "Mixed show wait failed to resume.");

                Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                    "A bound model bypassed the second request.");
                var retired = driver.Runtime.PendingTicket;
                var replacementCommands = LovePlusNativeCommands.CreateDefault(sink);
                var replacement = new ScenarioRuntime(new ScenarioGameState(), replacementCommands);
                resources.Bind(replacement, replacementCommands, _ => 1);
                source.DeliverAll();
                Require(driver.Runtime.LegacySkinshipResources == null && !barrier.IsComplete(retired),
                    "A rebound resource owner resumed its old VM.");
                driver.Runtime.ReportExternalFailure(new OperationCanceledException("Isolated show actor wait retired"));
                Require(!barrier.IsComplete(retired), "Cancelled show wait completed.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedMotionTimeWait()
        {
            var holder = new GameObject("Mixed motion time QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                using var session = new LovePlusExternalModelCommandSession(holder.transform, holder.AddComponent<LovePlusCharacterAvatarController>());
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Mixed motion time polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "scenarioSessionActive", true); Set(host, "scenarioFashionSession", session);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                Set(session, "active", true);
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink,
                    createRegisteredMotionWaitTicket: () => Call(host)));
                foreach (var native in new[] { 751, 752 })
                {
                    Set(session, "appearancePendingCount", 1);
                    Set(session, "bodyOwner", new LovePlusNativeMotionOwnerState(3, _ => 100, 2, 30));
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(native, 1000))) ==
                        ScenarioRuntimeStatus.Suspended, "Mixed motion time did not suspend.");
                    var ticket = driver.Runtime.PendingTicket;
                    Set(dynamicBackground, "loading", false);
                    Require(ticket.Kind == ScenarioTicketKind.AllPresentation && !barrier.IsComplete(ticket),
                        "Background completion bypassed the pending start or exact frame threshold.");
                    Set(session, "appearancePendingCount", 0);
                    Set(session, "bodyOwner", new LovePlusNativeMotionOwnerState(3, _ => 100, 2, 31));
                    if (native == 751) driver.Runtime.ObserveNativeMotionStart(0);
                    Set(dynamicBackground, "loading", true);
                    Require(!barrier.IsComplete(ticket), "Motion completion bypassed the remaining background.");
                    Set(dynamicBackground, "loading", false);
                    Require(barrier.IsComplete(ticket) && driver.ResumePending(999) == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Mixed motion time did not clear its slice.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckDateReturnWait(JToken rows)
        {
            var holder = new GameObject("Date return wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Date return polled unrelated presentation.")));
                var clock = new DateTime(2012, 4, 15, 16, 0, 0);
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(clock);
                appointments.SelectSpot(201);
                appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock);
                foreach (var row in rows.Where(row => !(bool)row["busy"]))
                {
                    var date = new LovePlusLoverDateScriptState();
                    var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                    var trailing = 0;
                    commands.Register(65501, _ => { trailing++; return ScenarioCommandResult.Completed(); });
                    driver.Initialize(new ScenarioGameState(), commands);
                    using var stage = new LovePlusLoverDateStageContext(date, entry);
                    if ((bool)row["present"])
                    {
                        date.Configure(commands);
                        stage.Bind(driver.Runtime);
                    }
                    var finalized = 0;
                    var completed = 0;
                    driver.Runtime.ExecutionFinalizing += (_, __) => finalized++;
                    driver.Runtime.ExecutionCompleted += (_, __) => completed++;
                    var terminal = (uint)row["after"] == 0x7ffffff0u;
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(6), LoverDateScriptSmokeTest.Call(133, (uint)row["requested_stage"]),
                        LoverDateScriptSmokeTest.Call(7), LoverDateScriptSmokeTest.Call(1), LoverDateScriptSmokeTest.Call(65501))) ==
                        ScenarioRuntimeStatus.Completed && trailing == (terminal ? 0 : 1) &&
                        finalized == 1 && completed == 1 && driver.Runtime.PendingTicket == null &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0 && date.Stage == (uint)row["actual_stage"],
                        "Date return did not retire the VM exactly once at the original boundary: " + driver.Runtime.Error);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedDateSelectionWait()
        {
            var holder = new GameObject("Mixed date selection QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Gift selection polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var open = typeof(LovePlusDemoBootstrap).GetMethod("OpenLoverSelectionWait", Private);
                foreach (var selectFirst in new[] { false, true })
                foreach (var cancel in new[] { false, true })
                {
                    var game = new ScenarioGameState();
                    var inventory = LovePlusLoverItemInventory.CreateNew();
                    LovePlusLoverGiftSession.BeginGiftSelection(inventory, new DateTime(2026, 11, 3));
                    Action choose = null;
                    Action<Func<bool>, Action> show = (current, complete) => choose = () =>
                    {
                        if (!current()) return;
                        LovePlusLoverGiftSession.SelectGift(game, inventory, cancel ? (int?)null : 464);
                        complete();
                    };
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    commands.Register(968, c => LovePlusLoverGiftSession.WaitForSelection(c,
                        () => throw new InvalidOperationException("Gift selection used an independent ticket."),
                        () => (ScenarioCommandResult)open.Invoke(host, new object[] { 968u, true, "qa", (Func<bool>)(() => true), show })),
                        replace: true);
                    driver.Initialize(game, commands);
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(968))) ==
                        ScenarioRuntimeStatus.Suspended, "Gift selection did not suspend.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Gift selection did not use the common wait.");
                    if (selectFirst) choose();
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(wait), "Gift selection skipped its remaining task.");
                    if (selectFirst) Set(dynamicBackground, "loading", false);
                    else choose();
                    Require(game.ReadGlobal(0) == (cancel ? 513u : 464u) &&
                        game.ReadGlobal(1) == (cancel ? 1u : 0u) && barrier.IsComplete(wait) &&
                        driver.ResumePending() == ScenarioRuntimeStatus.Completed, "Gift selection lost its original globals.");
                    game.WriteGlobal(0, 123);
                    choose();
                    Require(game.ReadGlobal(0) == 123, "Retired gift input rewrote the result.");
                }
                Debug.Log("LOVEPLUS_GIFT_MIXED_WAIT_OK");

                foreach (var selectFirst in new[] { false, true })
                {
                    var game = new ScenarioGameState();
                    var abilities = new LovePlusPlayerAbilityState(game);
                    abilities.Set(0, 255);
                    new LovePlusLoverStatisticsState(game).InitializeNewSave();
                    var preparation = new LovePlusLoverDatePreparation(game, LovePlusLoverItemInventory.CreateNew(),
                        0, new int[4], _ => false, false);
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    driver.Initialize(game, commands);
                    Action choose = null;
                    Action<Func<bool>, Action> show = (current, complete) => choose = () =>
                    {
                        if (!current()) return;
                        preparation.SelectAbility(new[] { 1, 0, 0, 0 });
                        complete();
                    };
                    preparation.Configure(commands, driver.Runtime, new DateTime(2026, 11, 3),
                        _ => throw new InvalidOperationException("Ability selection used an independent ticket."),
                        registeredAbilitySelector: () =>
                        {
                            Require(driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, 135 }),
                                "Ability selection started before joining its original registration slice.");
                            return (ScenarioCommandResult)open.Invoke(host,
                                new object[] { 135u, true, "qa", (Func<bool>)(() => true), show });
                        });
                    var program = NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(135, 7, 4, 1));
                    var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 1 };
                    program.blocks[0].state_out.accumulator = result;
                    program.blocks[0].terminator.value = result;
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended && !preparation.AbilitySelected,
                        "Ability selection did not wait for confirmation.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Ability selection did not suspend on the shared wait.");
                    if (selectFirst) choose();
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(wait), "Ability selection skipped its remaining task.");
                    if (selectFirst) Set(dynamicBackground, "loading", false);
                    else choose();
                    Require(preparation.AbilitySelected && barrier.IsComplete(wait) &&
                        driver.ResumePending(999) == ScenarioRuntimeStatus.Completed && driver.Runtime.ReturnValue == 3 &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Ability selection lost arity or its completion boundary.");
                    choose();
                }
                Debug.Log("LOVEPLUS_ABILITY_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedPhotographyWait()
        {
            var holder = new GameObject("Mixed photography QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Photography polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredPresentationWait", Private);
                var createPhotoWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredPhotographyWait", Private);
                foreach (var native in new[] { 949, 950 })
                foreach (var prefixCount in new[] { 1, LovePlusNativeAsyncRegistration.Capacity - 1, LovePlusNativeAsyncRegistration.Capacity })
                foreach (var photoFirst in new[] { false, true })
                {
                    var full = prefixCount == LovePlusNativeAsyncRegistration.Capacity;
                    var game = new ScenarioGameState();
                    LovePlusCameraWork.InitializeNewPlayer(game);
                    var photo = new LovePlusPhotographySession(game);
                    photo.Create();
                    photo.BindPoseOwners(_ => 2, () => 201, _ => 0, false);
                    photo.Prepare2D(0, 60);
                    if (native == 950) photo.MarkPresentationReady();
                    Set(host, "loverPhotography", photo);
                    photo.BindRegisteredWait((owner, id) => full
                        ? (ScenarioAsyncTicket)createPhotoWait.Invoke(host, new object[] { owner, id })
                        : (ScenarioAsyncTicket)createWait.Invoke(host,
                            new object[] { null, null, null, null, null, owner, null, 0u, null }));
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    photo.Configure(commands, _ => { }, _ => { },
                        _ => throw new InvalidOperationException("950 used an independent ticket."), () => { },
                        _ => throw new InvalidOperationException("949 used an independent ticket."));
                    driver.Initialize(game, commands);
                    Set(dynamicBackground, "loading", true);
                    var operations = Enumerable.Range(0, prefixCount).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                        .Append(LoverDateScriptSmokeTest.Call(native, 7)).ToArray();
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                        ScenarioRuntimeStatus.Suspended, "Photography did not suspend: " + driver.Runtime.Error);
                    var registered = driver.Runtime.RegisteredAsyncCommands;
                    Require(registered.Count == prefixCount + (full ? 0 : 1) && registered.Last() == (full ? 55u : (uint)native),
                        "Photography replaced the last registered command at capacity.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Photography did not use the common wait.");
                    void FinishPhoto()
                    {
                        if (native == 949) photo.MarkPresentationReady();
                        else photo.Finish();
                    }
                    if (photoFirst) FinishPhoto();
                    else Set(dynamicBackground, "loading", false);
                    var completedFirst = barrier.IsComplete(wait);
                    Require(completedFirst == (full && !photoFirst),
                        "Photography waited on an unregistered task or skipped a registered task.");
                    if (photoFirst) Set(dynamicBackground, "loading", false);
                    else if (!full) FinishPhoto();
                    Require((completedFirst || barrier.IsComplete(wait)) && driver.ResumePending(999) == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Photography did not finish its original slice.");
                    var results = (Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(driver.Runtime);
                    Require(results[operations.Length - 1] == 1, "Photography wait lost its original arity return.");
                }
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedSceneTouchWait()
        {
            var holder = new GameObject("Mixed scene touch QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var touch = holder.AddComponent<UnityScenarioTouchSink>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("212 polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "touchPresentation", touch); Set(host, "backgroundPresentation", background);
                Set(host, "allPresentationBarrier", barrier); Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredSceneTouchWait", Private);
                var completed = 0;
                touch.ConfigureHitResolver(p => (byte)p.x);
                touch.TouchWaitCompleted += _ => completed++;
                foreach (var prefixCount in new[] { LovePlusNativeAsyncRegistration.Capacity, LovePlusNativeAsyncRegistration.Capacity - 1, 1 })
                foreach (var timeout in new[] { false, true })
                {
                    var full = prefixCount == LovePlusNativeAsyncRegistration.Capacity;
                    var commands = LovePlusNativeCommands.CreateDefault(sink, touch: touch,
                        createRegisteredTouchWaitTicket: ticket =>
                            (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { ticket }));
                    driver.Initialize(new ScenarioGameState(), commands);
                    driver.Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    Set(dynamicBackground, "loading", true);
                    uint? observed = null;
                    driver.Runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id == 213) observed = result.ReturnValue;
                    };
                    var operations = Enumerable.Range(0, prefixCount).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                        .Append(LoverDateScriptSmokeTest.Call(212, 77, timeout ? 0u : 1000u))
                        .Append(LoverDateScriptSmokeTest.Call(213)).ToArray();
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                        ScenarioRuntimeStatus.Suspended, "212 did not enter the mixed wait.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait), "212 replaced the common wait.");
                    Require(driver.Runtime.RegisteredAsyncCommands.Last() == (full ? 55u : 212u),
                        "Touch wait replaced the last command in a saturated list.");
                    if (!timeout)
                    {
                        Require(!barrier.IsComplete(wait) && touch.HasPendingTouch == !full,
                            "212 did not respect the retained input registration.");
                        touch.FeedEditorPointerBegan(new Vector2(22, 0));
                        touch.FeedEditorPointerBegan(new Vector2(1, 0));
                    }
                    var expected = full ? 0u : timeout ? 5u : 2u;
                    Require(!barrier.IsComplete(wait) && !touch.HasPendingTouch &&
                        touch.GetLastTouchStatus() == expected && !observed.HasValue, "212 lost its result or skipped the background.");
                    Require(touch.HandshakeVisible == full,
                        "A saturated table changed the original unpolled handshake, or a completed input retained it.");
                    Set(dynamicBackground, "loading", false);
                    Require(barrier.IsComplete(wait) && driver.ResumePending(999) == ScenarioRuntimeStatus.Completed &&
                        observed == expected && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        "213 did not read the published result after both tasks completed.");
                    var results = (Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(driver.Runtime);
                    Require(results[prefixCount] == 2, "212 lost the original arity on resume.");
                }
                var absentCommands = LovePlusNativeCommands.CreateDefault(sink, touch: touch,
                    createAllWaitTicket: () => Call(host));
                driver.Initialize(new ScenarioGameState(), absentCommands);
                uint? absentResult = null;
                driver.Runtime.NativeCommandExecuted += (context, result) =>
                { if (context.Operation.function_id == 213) absentResult = result.ReturnValue; };
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(212, 99), LoverDateScriptSmokeTest.Call(213))) == ScenarioRuntimeStatus.Completed &&
                    absentResult == 5 && !touch.HasPendingTouch && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                    "Absent Process212 waited for a foreign input owner or changed213.");
                var stale = touch.CreateTouchWaitTicket(0);
                touch.CancelPendingTouches();
                Require(completed == 4 && !touch.IsComplete(stale) && !touch.HasPendingTouch,
                    "A cancelled or completed touch was published again.");
                Debug.Log("LOVEPLUS_SCENE_TOUCH_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedFoodInputWait()
        {
            var holder = new GameObject("Mixed food input QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Food input polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredFoodInputWait", Private);
                foreach (var native in new[] { 534, 547, 549, 555 })
                foreach (var inputFirst in new[] { false, true })
                {
                    ulong now = 0;
                    using var input = new LovePlusFoodInputSession(() => now);
                    if (native != 555)
                    {
                        input.BindReadinessPhase(new LovePlusFoodInputReadinessPhase(15));
                        input.Execute(533, Array.Empty<uint>());
                    }
                    input.BindRegisteredWait(owner => (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    input.Configure(commands);
                    driver.Initialize(new ScenarioGameState(), commands);
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(native, 10))) ==
                        ScenarioRuntimeStatus.Suspended, "Food input did not suspend.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Food input did not use the common wait.");
                    void FinishInput()
                    {
                        if (native == 555) now = input.Deadline;
                        else Require(!input.Advance(false, false) && input.Read(LovePlusFoodInputSession.Ready) == 1,
                            "The actual task frame must publish Ready without directly resuming the VM.");
                    }
                    if (inputFirst) FinishInput();
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(wait), "Food input skipped its remaining task.");
                    if (inputFirst) Set(dynamicBackground, "loading", false);
                    else FinishInput();
                    Require(barrier.IsComplete(wait) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        !input.WaitActive && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        "Food input did not finish its original slice.");
                }
                var surfaceObject = new GameObject("Food pointer QA", typeof(RectTransform));
                surfaceObject.transform.SetParent(holder.transform, false);
                var surface = surfaceObject.AddComponent<LovePlusFoodPointerSurface>();
                using var feeding = new LovePlusFoodInputSession(() => 0);
                var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left, pointerId = 7 };
                feeding.Execute(533, Array.Empty<uint>());
                feeding.Execute(539, new[] { 1000u });
                surface.BindInput(feeding);
                surface.OnPointerDown(pointer);
                surface.BindInput(feeding);
                Require(surface.Held && surface.ConsumePress(), "The active feeding window discarded a fresh press.");
                surface.OnPointerUp(pointer);
                surface.OnPointerDown(pointer);
                feeding.Execute(540, Array.Empty<uint>());
                feeding.Execute(539, new[] { 1000u });
                surface.BindInput(feeding);
                Require(!surface.Held && !surface.ConsumePress(), "A closed feeding window left a press in the next round.");
                surface.OnPointerDown(pointer);
                Require(surface.Held && surface.ConsumePress(), "The next feeding window rejected its own press.");
                feeding.Execute(540, Array.Empty<uint>());
                feeding.Execute(545, Array.Empty<uint>());
                feeding.Execute(547, Array.Empty<uint>());
                surface.BindInput(feeding);
                surface.OnPointerDown(pointer);
                feeding.Execute(550, new[] { 1000u });
                surface.BindInput(feeding);
                Require(!surface.Held && !surface.ConsumePress(), "A choosing press leaked into the drag window.");
                surface.OnPointerDown(pointer);
                feeding.AdvanceTouch(surface.Held, surface.ConsumePress(), 0, 0);
                Require(feeding.Drag.Selected, "Fresh drag window did not capture the fork.");
                feeding.Execute(549, Array.Empty<uint>());
                feeding.Execute(551, Array.Empty<uint>());
                surface.BindInput(feeding);
                surface.OnPointerUp(new PointerEventData(null) { button = PointerEventData.InputButton.Left, pointerId = 8 });
                Require(surface.Held && feeding.Drag.Selected && !surface.ConsumePress(), "Closing a food window discarded its acquired drag.");
                feeding.AdvanceTouch(surface.Held, false, 0, 0);
                surface.OnPointerUp(pointer);
                feeding.AdvanceTouch(surface.Held, false, 0, 0);
                Require(!surface.Held && !feeding.Drag.Selected && feeding.Read(LovePlusFoodInputSession.MeResult) == 0,
                    "Late release escaped the closed drop window or kept its drag captured.");
                Debug.Log("LOVEPLUS_FOOD_INPUT_MIXED_WAIT_OK: scoped waits and pointer edges across feeding windows.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedFoodKvsWait()
        {
            var holder = new GameObject("Mixed food KVS QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Food KVS polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredFoodKvsWait", Private);
                const uint key = 0x08abcef8;
                foreach (var readyFirst in new[] { false, true })
                {
                    var dirty = true;
                    using var kvs = new LovePlusProcessKvsWait(hash => hash == key && dirty);
                    kvs.BindRegisteredWait(owner => (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    kvs.Configure(commands);
                    driver.Initialize(new ScenarioGameState(), commands);
                    Set(dynamicBackground, "loading", true);
                    uint selector = 0;
                    driver.Runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id == 562)
                            Require(result.ReturnValue == (uint)context.Arguments.Count, "562 lost its arity.");
                        if (context.Operation.function_id == 563) selector = result.ReturnValue;
                    };
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(562, key),
                        LoverDateScriptSmokeTest.Call(562), LoverDateScriptSmokeTest.Call(563, 0x9b758429))) ==
                        ScenarioRuntimeStatus.Suspended, "Food KVS did not suspend.");
                    var wait = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Food KVS did not use the common wait.");
                    if (readyFirst) dirty = false;
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(wait) && !kvs.Advance(), "Food KVS skipped its remaining task.");
                    if (readyFirst) Set(dynamicBackground, "loading", false);
                    else dirty = false;
                    Require(barrier.IsComplete(wait) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        selector == key && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        "562 did not preserve its selected hash or clear the completed slice.");
                }
                Debug.Log("LOVEPLUS_FOOD_KVS_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        public static void RunFoodLoadWaitFromCommandLine()
        {
            CheckMixedFoodLoadWait();
            CheckMissingFoodLoadReceiver();
            Debug.Log("LOVEPLUS_FOOD_LOAD_WAIT_COMPLETION_PASS mixed=6 absentReceiver=2 wrongArity=1");
        }

        private static void CheckMissingFoodLoadReceiver()
        {
            var holder=new GameObject("Missing FoodDraw receiver wait QA");holder.SetActive(false);
            try
            {
                var host=holder.AddComponent<LovePlusDemoBootstrap>();
                var sink=holder.AddComponent<UnityScenarioPresentationSink>();
                var driver=holder.AddComponent<ScenarioRuntimeDriver>();
                var barrier=new ScenarioAllPresentationBarrier(()=>throw new InvalidOperationException("Food wait polled unrelated presentation."));
                Set(host,"scenarioPresentation",sink);Set(host,"scenarioDriver",driver);Set(host,"allPresentationBarrier",barrier);
                var method=typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicketCore",Private);
                for(var test=0;test<3;test++)
                {
                    var native=test==0?564:569;
                    var commands=LovePlusNativeCommands.CreateDefault(sink,createAllWaitTicket:()=>
                        (ScenarioAsyncTicket)method.Invoke(host,new object[]{null}));
                    driver.Initialize(new ScenarioGameState(),commands);
                    LovePlusFoodDrawCommands.Bind(driver.Runtime,new LovePlusFoodDrawCommands.Inputs
                        {ManagerPresent=false,FoodChildPresent=false,ReadPlayerGirl=()=>0});
                    var key=native==564?LovePlusLoverFoodManagerState.InitializedHash:LovePlusLoverFoodManagerState.FoodsetHash;
                    var wrongArity=test==2;
                    if(!wrongArity && native==569)driver.Runtime.ProcessKvs.Register(key);
                    var args=wrongArity?Array.Empty<uint>():new uint[]{1};
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(native,args),LoverDateScriptSmokeTest.Call(1)))==ScenarioRuntimeStatus.Suspended,
                        "Full native1 consumer completed an absent FoodDraw receiver.");
                    var wait=driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime,wait)&&!barrier.IsComplete(wait),"Missing food result did not remain pending.");
                    if(wrongArity)driver.Runtime.ProcessKvs.Register(key);
                    driver.Runtime.ProcessKvs.Publish(key,1);
                    Require(barrier.IsComplete(wait)&&driver.ResumePending()==ScenarioRuntimeStatus.Completed,
                        "Full native1 did not observe real KVS completion.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }
        private static void CheckMixedFoodLoadWait()
        {
            var holder = new GameObject("Mixed food load QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Food load polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredFoodLoadWait", Private);
                foreach (var native in new[] { 564, 569, 661 })
                foreach (var loadFirst in new[] { false, true })
                {
                    using var manager = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(),
                        0, _ => { }, _ => { }, () => { });
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    manager.BindRegisteredLoadWait(owner =>
                        (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                    driver.Initialize(new ScenarioGameState(), commands);
                    manager.Configure(commands, driver.Runtime);
                    if (native != 564)
                    {
                        manager.BeginInitialize();
                        Require(manager.CompleteInitialLoad(manager.PendingTicket), "Foodset fixture needs initialized resources.");
                    }
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(native, 0))) ==
                        ScenarioRuntimeStatus.Suspended, "Food load did not enter its registered wait.");
                    var wait = driver.Runtime.PendingTicket;
                    var load = manager.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                        "Food load replaced the common ticket.");
                    bool CompleteLoad() => native == 564 ? manager.CompleteInitialLoad(load) :
                        manager.CompleteFoodsetPresentation(load);
                    if (loadFirst) Require(CompleteLoad(), "Food load callback was rejected.");
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(wait), "Food load skipped its remaining task.");
                    if (loadFirst) Set(dynamicBackground, "loading", false);
                    else Require(CompleteLoad(), "Food load callback was rejected.");
                    Require(!CompleteLoad() && barrier.IsComplete(wait) &&
                        driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "Food load did not finish its original slice.");
                    if (native == 661)
                        Require(manager.IsLunchBox && manager.FoodsetPresentationReady,
                            "The 661 wait lost its assembled lunchbox.");
                }
                Debug.Log("LOVEPLUS_FOOD_LOAD_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedFoodMenuWait()
        {
            var holder = new GameObject("Mixed food ordering QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(() =>
                    throw new InvalidOperationException("Food ordering polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicketCore", Private);
                foreach (var menuFirst in new[] { false, true })
                {
                    var game = new ScenarioGameState();
                    LovePlusLoverCouponInventory.InitializeNewPlayer(game);
                    using var menu = new LovePlusLoverFoodMenuSession(game, new LovePlusLoverWallet(),
                        new DateTime(2026, 10, 15, 12, 0, 0), null, _ => { });
                    var commands = LovePlusNativeCommands.CreateDefault(sink);
                    menu.Configure(commands, owner => (ScenarioAsyncTicket)createWait.Invoke(host, new object[] { owner }));
                    driver.Initialize(game, commands);
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(816, 1, 5),
                        LoverDateScriptSmokeTest.Call(563, LovePlusLoverFoodMenuSession.ResultHash))) ==
                        ScenarioRuntimeStatus.Suspended, "Food ordering did not enter its native wait.");
                    var ticket = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                        "Food ordering did not join the registered wait.");
                    var purchase = menu.PendingTicket;
                    var food = menu.Candidates.First(menu.CanPurchase);
                    var balance = menu.Balance;
                    void Buy() => Require(menu.TryComplete(purchase, food) && !menu.TryComplete(purchase, food) &&
                        menu.Balance == balance - menu.Price(food), "The food order must charge exactly once.");
                    if (menuFirst) Buy();
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(ticket), "Food ordering skipped its remaining task.");
                    if (menuFirst) Set(dynamicBackground, "loading", false);
                    else Buy();
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0 && menu.SelectedFood == food,
                        "Food ordering failed to finish its original slice.");
                }
                Debug.Log("LOVEPLUS_FOOD_MENU_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedFreeTimeWait()
        {
            var holder = new GameObject("Mixed free time wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Mixed free time polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "CallingDate"));
                using var freeTime = new LovePlusLoverFreeTimeSession((_, _) => { }, _ => { });
                var process = new LovePlusLoverScriptProcessState();
                freeTime.BindProcess(process);
                Set(host, "callingDateFreeTime", freeTime);
                foreach (var menuFirst in new[] { false, true })
                {
                    var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                    freeTime.ConfigureCallingDate(commands, () => 0);
                    driver.Initialize(new ScenarioGameState(), commands);
                    driver.Runtime.LoverScriptProcess = process;
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(525, 11, 0), LoverDateScriptSmokeTest.Call(526),
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(1),
                        LoverDateScriptSmokeTest.Call(531))) == ScenarioRuntimeStatus.Suspended,
                        "Calling Date free time and background did not suspend.");
                    var ticket = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                        "Free time replaced the registered VM wait.");
                    var generation = freeTime.Generation;
                    Require(freeTime.SubmitBackgroundFeedback(generation, false) && !barrier.IsComplete(ticket),
                        "Free time finished before close acknowledgement.");
                    if (menuFirst) Require(freeTime.CompleteClose(generation), "Menu close was not acknowledged.");
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(ticket), "Mixed wait skipped the remaining owner.");
                    if (menuFirst) Set(dynamicBackground, "loading", false);
                    else Require(freeTime.CompleteClose(generation), "Menu close was not acknowledged.");
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        !freeTime.IsActive && driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        "Mixed free time did not reach script cleanup.");
                }
                foreach (var (full, duration, closeMenuFirst) in new[]
                    { (false, 0u, false), (true, uint.MaxValue, false), (false, uint.MaxValue, true) })
                {
                    var createTimerWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateRegisteredTimerWait", Private);
                    var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host),
                        createRegisteredTimerWaitTicket: milliseconds =>
                            (ScenarioAsyncTicket)createTimerWait.Invoke(host, new object[] { milliseconds }));
                    freeTime.ConfigureCallingDate(commands, () => 0);
                    driver.Initialize(new ScenarioGameState(), commands);
                    driver.Runtime.LoverScriptProcess = process;
                    Set(dynamicBackground, "loading", true);
                    var operations = new List<ScenarioOperation> { LoverDateScriptSmokeTest.Call(525, 11, 0) };
                    for (var i = 0; i < (full ? LovePlusNativeAsyncRegistration.Capacity : 1); i++)
                        operations.Add(LoverDateScriptSmokeTest.Call(55, 0));
                    operations.Add(LoverDateScriptSmokeTest.Call(5, duration));
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations.ToArray())) ==
                        ScenarioRuntimeStatus.Suspended, "Calling Date timer did not suspend for its registered background.");
                    var ticket = driver.Runtime.PendingTicket;
                    Require(barrier.OwnsScopedWait(driver.Runtime, ticket) && !barrier.IsComplete(ticket),
                        "An unrelated Calling Date menu replaced the timer's registered wait, full=" + full);
                    Require(!driver.Runtime.RegisteredAsyncCommands.Contains(526u) && freeTime.IsActive &&
                        driver.Runtime.RegisteredAsyncCommands.Count == (full ? LovePlusNativeAsyncRegistration.Capacity : 2),
                        "The timer fixture did not preserve the actual command registration boundary.");
                    if (closeMenuFirst)
                    {
                        var generation = freeTime.Generation;
                        Require(freeTime.SubmitBackgroundFeedback(generation, false) && freeTime.CompleteClose(generation),
                            "Calling Date timer fixture could not close its unrelated menu.");
                        Set(dynamicBackground, "loading", false);
                        Require(!barrier.IsComplete(ticket), "Closing the Calling Date menu bypassed its registered timer.");
                        driver.Runtime.ReportExternalFailure(new OperationCanceledException("Calling Date long timer QA cancelled"));
                        Require(!barrier.IsComplete(ticket), "The cancelled Calling Date timer accepted its retired ticket.");
                        freeTime.End();
                        continue;
                    }
                    Set(dynamicBackground, "loading", false);
                    Require(barrier.IsComplete(ticket) && driver.ResumePending(999) == ScenarioRuntimeStatus.Completed &&
                        freeTime.IsActive && freeTime.CreateAllWaitTicket() != null &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0,
                        "Calling Date timer incorrectly required its unregistered menu to close, full=" + full);
                    freeTime.End();
                }
                Debug.Log("LOVEPLUS_FREE_TIME_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedRenewalInterludeWait()
        {
            var holder = new GameObject("Mixed renewal interlude wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Renewal interlude polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                foreach (var native in new uint[] { 1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1177 })
                {
                    foreach (var completion in new[] { "absent", "interludeFirst", "backgroundFirst", "newRuntime", "otherInterlude" })
                    {
                        var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                        commands.Register(native, context =>
                        {
                            if (completion != "absent")
                            {
                                Set(host, "renewalInterludeCommand", native);
                                Set(host, "loverRenewalParent", context.Runtime);
                            }
                            return ScenarioCommandResult.Completed(1);
                        }, replace: true);
                        driver.Initialize(new ScenarioGameState(), commands);
                        Set(dynamicBackground, "loading", true);
                        Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                            LoverDateScriptSmokeTest.Call((int)native), LoverDateScriptSmokeTest.Call(55, 0),
                            LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                            $"Renewal {native} did not wait for its registered background.");
                        var ticket = driver.Runtime.PendingTicket;
                        Require(!barrier.IsComplete(ticket), "Renewal wait bypassed its registered background.");
                        if (completion == "interludeFirst")
                        {
                            Set(host, "renewalInterludeCommand", 0u);
                            Require(!barrier.IsComplete(ticket), "Renewal wait bypassed a still-active background.");
                        }
                        Set(dynamicBackground, "loading", false);
                        if (completion == "backgroundFirst")
                            Require(!barrier.IsComplete(ticket), "Renewal wait bypassed a still-active interlude.");
                        if (completion == "newRuntime")
                            Set(host, "loverRenewalParent", new ScenarioRuntime(new ScenarioGameState(), commands));
                        else if (completion == "otherInterlude")
                            Set(host, "renewalInterludeCommand", native == 1151 ? 1152u : 1151u);
                        else if (completion == "backgroundFirst")
                            Set(host, "renewalInterludeCommand", 0u);
                        Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                            driver.Runtime.RegisteredAsyncCommands.Count == 0, $"Renewal {native}/{completion} retained its slice.");
                        Set(host, "renewalInterludeCommand", 0u);
                        Set(host, "loverRenewalParent", null);
                    }
                }
                Debug.Log("LOVEPLUS_RENEWAL_INTERLUDE_MIXED_WAIT_OK cases=45");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedLplusTableWait()
        {
            var holder = new GameObject("Mixed L+ table wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Mixed L+ table polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "LplusHome"));
                foreach (var tableFirst in new[] { false, true })
                {
                    var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                    var resource = new TaskCompletionSource<bool>();
                    using var table = new LovePlusLplusTableTask(_ => resource.Task, () => { });
                    driver.Initialize(new ScenarioGameState(), commands);
                    LovePlusLplusTableCommands.Bind(driver.Runtime, new LovePlusLplusTableCommands.Inputs
                        { LplusPresent = true, Lplus = table });
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(485, 3), LoverDateScriptSmokeTest.Call(55, 0),
                        LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                        "L+ table and background wait did not suspend: " + driver.Runtime.Error);
                    var ticket = driver.Runtime.PendingTicket;
                    Require(!barrier.IsComplete(ticket), "L+ wait completed with two active tasks.");
                    if (tableFirst)
                    {
                        resource.SetResult(true);
                    }
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(ticket), "L+ wait bypassed its remaining registered task.");
                    if (tableFirst) Set(dynamicBackground, "loading", false);
                    else
                    {
                        resource.SetResult(true);
                    }
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.RegisteredAsyncCommands.Count == 0, "L+ mixed table wait failed to clear its slice.");
                }
                Debug.Log("LOVEPLUS_LPLUS_TABLE_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckMixedDateMapWait()
        {
            var holder = new GameObject("Mixed Date map wait QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("Mixed Date map polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(host, "allPresentationBarrier", barrier);
                Set(background, "dynamicPresentation", dynamicBackground);
                var clock = new DateTime(2012, 4, 15, 16, 0, 0);
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(clock);
                appointments.SelectSpot(201);
                appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock);
                var confirm = typeof(LovePlusDemoBootstrap).GetMethod("TryCompleteLoverDateRainyMap", Private);
                foreach (var path in new[] { "map-first", "background-first", "retired" })
                {
                    var game = new ScenarioGameState();
                    for (var i = 0; i < 112; i++) game.WriteNativeValue(0xa5f60100u + (uint)i, 1u | (10u << 8));
                    var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () => Call(host));
                    driver.Initialize(game, commands);
                    var runtime = driver.Runtime;
                    using var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(), entry);
                    stage.Bind(runtime);
                    stage.BindProcess(commands, new LovePlusLoverScriptProcessState());
                    runtime.ScriptWeather = 0;
                    stage.BindRainyMap(commands, runtime, null, menu => menu.BindRegisteredProcess(runtime));
                    Set(dynamicBackground, "loading", true);
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(124, 6),
                        LoverDateScriptSmokeTest.Call(1), LoverDateScriptSmokeTest.Call(818))) ==
                        ScenarioRuntimeStatus.Suspended, "Mixed Date map did not suspend.");
                    var menu = stage.RainyMap;
                    var menuTicket = menu.PendingTicket;
                    var vmTicket = runtime.PendingTicket;
                    var selected = menu.Candidates.First().Spot;
                    bool Choose(ScenarioAsyncTicket ticket) =>
                        (bool)confirm.Invoke(host, new object[] { runtime, menu, ticket, selected });
                    Require(!Choose(new ScenarioAsyncTicket(ScenarioTicketKind.Platform)), "Wrong map ticket was accepted.");
                    if (path == "retired")
                    {
                        stage.Dispose();
                        Set(dynamicBackground, "loading", false);
                        Require(!Choose(menuTicket) && !barrier.IsComplete(vmTicket), "Retired map resumed or published a choice.");
                        runtime.ReportExternalFailure(new OperationCanceledException("Isolated Date map retired"));
                        Require(!barrier.IsComplete(vmTicket), "Cancelled map wait was consumed.");
                        continue;
                    }
                    if (path == "background-first")
                    {
                        Set(dynamicBackground, "loading", false);
                        Require(!barrier.IsComplete(vmTicket), "Background completion bypassed the map.");
                    }
                    Require(Choose(menuTicket) && !Choose(menuTicket) && runtime.PendingTicket == vmTicket &&
                        menu.NativeSelectedMap == uint.MaxValue, "Map input published or resumed before its retained poll.");
                    Require(!barrier.IsComplete(vmTicket) && menu.NativeSelectedMap == (uint)selected,
                        "Map retirement must publish once but still return busy.");
                    if (path == "map-first")
                    {
                        Require(!barrier.IsComplete(vmTicket), "Map completion bypassed the background.");
                        Set(dynamicBackground, "loading", false);
                    }
                    Require(barrier.IsComplete(vmTicket) && menu.NativeSelectedMap == (uint)selected &&
                        driver.ResumePending() == ScenarioRuntimeStatus.Completed,
                        "Combined map wait did not resume.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckTaskChain()
        {
            var holder = new GameObject("Native50 registered task chain QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var avatar = holder.AddComponent<LovePlusCharacterAvatarController>();
                using var session = new LovePlusExternalModelCommandSession(holder.transform, avatar);
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "scenarioFashionSession", session); Set(host, "scenarioSessionActive", true);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => true));
                Set(session, "active", true);
                sink.MotionCompletionResolver = (Func<ScenarioAsyncTicket, bool>)Delegate.CreateDelegate(typeof(Func<ScenarioAsyncTicket, bool>), host,
                    typeof(LovePlusDemoBootstrap).GetMethod("IsScenarioMotionWaitComplete", Private));
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () =>
                {
                    Require(driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u, 50u }), "Native50 lost its once-preserved multi-command registration.");
                    ArmCache(sink);
                    var ticket = Call(host);
                    Require(ticket?.MotionWaitKind == ScenarioMotionWaitKind.ModelTask && unchecked((short)ticket.Payload) == -1 &&
                        !sink.DialogueCache.ReplayWaitPending, "All-wait50 did not consume the cleared original selector/cache boundary.");
                    return ticket;
                }));
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(6),
                    LoverDateScriptSmokeTest.Call(50, 545), LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                    "Native50 chain did not suspend.");
                Require(!sink.IsComplete(driver.Runtime.PendingTicket), "Native50 chain bypassed a missing task manager.");
                Set(session, "active", false);
                Require(sink.IsComplete(driver.Runtime.PendingTicket), "Absent native50 actor did not complete.");
                Require(driver.ResumePending() == ScenarioRuntimeStatus.Suspended && sink.IsComplete(driver.Runtime.PendingTicket),
                    "Native50 -> all-wait50 waited for unrelated busy presentation.");
                Require(driver.ResumePending() == ScenarioRuntimeStatus.Completed && driver.Runtime.MotionTaskSelector == -1,
                    "Native50 -> all-wait50 did not finish with its task selector cleared.");
                driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program());
                Require(driver.Runtime.RegisteredAsyncCommands.Count == 0, "A new script inherited the retired task registrations.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void CheckChain(int native, bool busy, bool cancel)
        {
            var holder = new GameObject("Registered all-wait QA " + native); holder.SetActive(false);
            LovePlusExternalModelCommandSession releaseSession = null;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var audio = holder.AddComponent<UnityScenarioAudioSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                audio.Initialize(new LovePlusAudioDocument(), null);
                Set(host, "scenarioPresentation", sink); Set(host, "audioPresentation", audio); Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => busy));
                var owner = new LovePlusNativeMotionOwnerState(3, _ => 1, 2);
                var session = new LovePlusExternalModelCommandSession(holder.transform, holder.AddComponent<LovePlusCharacterAvatarController>());
                Set(session, "active", true); Set(session, "bodyOwner", owner);
                if (native == 51)
                {
                    releaseSession = session;
                    Set(session, "motionManager", new LovePlusNativeMotionManagerState());
                    Set(session, "loaded", LovePlusMotionWaitSmokeTest.ReleaseFixture(holder));
                }
                Set(host, "scenarioFashionSession", session); Set(host, "scenarioSessionActive", true);
                sink.MotionCompletionResolver = (Func<ScenarioAsyncTicket, bool>)Delegate.CreateDelegate(typeof(Func<ScenarioAsyncTicket, bool>), host,
                    typeof(LovePlusDemoBootstrap).GetMethod("IsScenarioMotionWaitComplete", Private));
                var commands = LovePlusNativeCommands.CreateDefault(sink, audio: audio, createAllWaitTicket: () =>
                {
                    Require(driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u, (uint)native }),
                        "Resuming blocking native lost the multi-command list that original+304 preserves once.");
                    ArmCache(sink);
                    var ticket = Call(host);
                    Require(!sink.DialogueCache.ReplayWaitPending, "A selected native wait retained stale cached confirmation.");
                    Require(native == 51 ? ticket?.Kind == ScenarioTicketKind.Motion && ticket.MotionWaitKind == ScenarioMotionWaitKind.Release :
                        ticket?.Kind == ScenarioTicketKind.Audio && ticket.Payload == (uint)(native == 20 ? ScenarioAudioWaitKind.Voice : ScenarioAudioWaitKind.SoundEffect),
                        "cmdAllWait selected rendered busy state instead of its final registration.");
                    return ticket;
                });
                driver.Initialize(new ScenarioGameState(), commands);
                var status = driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(6), LoverDateScriptSmokeTest.Call(native), LoverDateScriptSmokeTest.Call(1)));
                Require(status == ScenarioRuntimeStatus.Suspended, "Blocking native did not suspend.");
                var first = driver.Runtime.PendingTicket;
                var rejected = false;
                try { driver.Runtime.Resume(new ScenarioAsyncTicket(first.Kind)); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected && driver.Runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u, (uint)native }), "Wrong ticket consumed the native list.");
                if (native == 51)
                {
                    Require(!sink.IsComplete(first) && owner.Release, "Actual motion consumer did not request release.");
                    for (var i = 0; !owner.Complete && i < 30; i++) owner.Tick(50);
                    Require(sink.IsComplete(first), "Actual released phase did not complete.");
                }
                else Require(audio.IsComplete(first) && !audio.IsComplete(first), "Actual empty audio wait did not complete once.");
                status = driver.ResumePending();
                Require(status == ScenarioRuntimeStatus.Suspended, "Blocking native -> all-wait chain failed: " + driver.Runtime.Error);
                var second = driver.Runtime.PendingTicket;
                if (cancel)
                {
                    driver.Runtime.ReportExternalFailure(new OperationCanceledException("Retired isolated scene"));
                    audio.ResetAtPortableBoundary();
                    Require(driver.Runtime.PendingTicket == null && driver.Runtime.RegisteredAsyncCommands.Count == 0 && !audio.IsComplete(second), "Cancellation retained a list or audio ticket.");
                    return;
                }
                Require(native == 51 ? sink.IsComplete(second) : audio.IsComplete(second), "All-wait ticket has no actual consumer.");
                Require(driver.ResumePending() == ScenarioRuntimeStatus.Completed, "Special wait did not finish.");
                var staleRejected = false;
                try { driver.Runtime.Resume(first); } catch (InvalidOperationException) { staleRejected = true; }
                Require(staleRejected, "A stale ticket resumed the completed chain.");
            }
            finally
            {
                if (releaseSession != null) Set(releaseSession, "loaded", null);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void CheckAbsentAudio()
        {
            foreach (var native in new[] { 20, 21 })
            {
                var holder = new GameObject("Absent audio all-wait QA"); holder.SetActive(false);
                try
                {
                    var host = holder.AddComponent<LovePlusDemoBootstrap>();
                    var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                    var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                    Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                    var fallbackPolls = 0;
                    Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => { fallbackPolls++; return false; }));
                    driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () =>
                    {
                        Require(driver.Runtime.RegisteredAsyncCommands.Count == 0,
                            "An immediately completed audio wait left its single registration in the next VM slice.");
                        return Call(host);
                    }));
                    Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native), LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Completed &&
                        fallbackPolls == 1, "The next all-wait did not select its own presentation fallback: " + driver.Runtime.Error);
                }
                finally { UnityEngine.Object.DestroyImmediate(holder); }
            }
        }

        private static void CheckSaturatedWait(int native, bool busy)
        {
            var fallbackCalls = 0;
            ScenarioAsyncTicket Wait()
            {
                fallbackCalls++;
                return busy ? new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation) : null;
            }
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null,
                createAllWaitTicket: Wait, createRegisteredMotionWaitTicket: Wait));
            var operations = Enumerable.Range(0, LovePlusNativeAsyncRegistration.Capacity)
                .Select(_ => LoverDateScriptSmokeTest.Call(6))
                .Append(LoverDateScriptSmokeTest.Call(native, 7)).ToArray();
            Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                (busy ? ScenarioRuntimeStatus.Suspended : ScenarioRuntimeStatus.Completed) && fallbackCalls == 1,
                "Native" + native + " ignored the saturated registry's previous final command.");
            if (busy)
            {
                Require(runtime.PendingTicket.Kind == ScenarioTicketKind.AllPresentation, "Saturated wait selected the wrong ticket.");
                Require(runtime.Resume(runtime.PendingTicket, 999) == ScenarioRuntimeStatus.Completed, "Saturated wait did not resume.");
            }
            Require(runtime.RegisteredAsyncCommands.Count == 0, "Saturated wait retained its consumed registry.");
            var results = (System.Collections.Generic.Dictionary<int, uint>)typeof(ScenarioRuntime)
                .GetField("operationResults", Private).GetValue(runtime);
            Require(results[operations.Length - 1] == 1, "Saturated wait lost its original arity result.");
        }
        private static void ArmCache(UnityScenarioPresentationSink sink)
        {
            var line = new SceneDialogueLine();
            typeof(SceneDialogueLine).GetProperty("Text").SetValue(line, "Caller before special wait");
            typeof(SceneDialogueLine).GetProperty("VoiceCues").SetValue(line, new[] { new SceneVoiceCue() });
            sink.DialogueCache = new LovePlusOrdinaryDialogueCache(); sink.DialogueCache.Capture(line); sink.DialogueCache.Replay(new Sink());
        }
        private static ScenarioAsyncTicket Call(object host) => (ScenarioAsyncTicket)host.GetType().GetMethod("CreateScenarioAllWaitTicket", Private).Invoke(host, null);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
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
