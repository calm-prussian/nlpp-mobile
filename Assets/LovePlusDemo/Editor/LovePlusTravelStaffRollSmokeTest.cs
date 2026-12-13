using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTravelStaffRollSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly (int hold, int end)[,] Timing =
        {
            { (5122, 5303), (3442, 3503) },
            { (5112, 5293), (3449, 3510) },
            { (5112, 5293), (3452, 3513) },
        };

        public static void RunPlaybackFromCommandLine()
        {
            for (byte mode = 1; mode <= 3; mode++)
            for (var clock = 0; clock < 2; clock++)
            {
                var playback = new LovePlusTravelStaffRollPlayback(0, mode);
                var (hold, end) = Timing[mode - 1, clock];
                var elapsed = clock == 0 ? 16_666_667ul : 50_000_000ul;
                for (var tick = 1; tick <= end + 1; tick++)
                {
                    playback.Tick(elapsed);
                    Require(playback.IsHolding == (tick >= hold) && playback.IsComplete == (tick >= end),
                        $"Travel staff roll mode {mode}, clock {clock} differs from ARM at tick {tick}.");
                }
                var row = Enumerable.Range(0, LovePlusTravelStaffRollPlayback.StripCount)
                    .Select(playback.StripRow).Single(index => index >= 0);
                var text = playback.ColumnText(row, 0, (category, index) => $"{category:x4}:{index}");
                Require(text == $"240{mode}:498\n240{mode}:499", "Terminal credit lookup changed.");
            }
            VerifyCommandOwner();
            Debug.Log("LOVEPLUS_TRAVEL_STAFF_ROLL_PLAYBACK_OK");
        }

        private static void VerifyCommandOwner()
        {
            var root = new GameObject("Travel staff roll command QA", typeof(RectTransform));
            try
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var state = new ScenarioGameState();
                var process = new LovePlusLoverScriptProcessState();
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                var component = root.AddComponent<LovePlusTravelStaffRoll>();
                component.Configure(runtime, commands, (RectTransform)root.transform, null, (_, __) => string.Empty, error => throw error);
                uint Run(int id, params uint[] args) =>
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
                object Playback() => typeof(LovePlusTravelStaffRoll).GetField("playback", Private).GetValue(component);

                Require(Run(1130, 0x102, 1) == 2 && component.IsPending(runtime), "1130 did not start its two-argument roll.");
                var original = Playback();
                Require(Run(1130, 1) == 1 && ReferenceEquals(original, Playback()), "Wrong arity replaced the running roll.");
                Require(Run(1130, 3, 2) == 2 && !ReferenceEquals(original, Playback()), "1130 did not replace its own roll.");
                var foreign = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                Require(foreign.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1132))) ==
                    ScenarioRuntimeStatus.Faulted && component.IsPending(runtime), "A foreign VM queried the current roll.");
                Require(Run(1131) == 0 && Run(1131, 5) == 1 && !component.IsPending(runtime),
                    "1131 did not release its roll or preserve arity when repeated.");
                component.Retire();
                Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1132))) ==
                    ScenarioRuntimeStatus.Faulted, "A retired VM still queried travel credits.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void RunOriginalCreditsFromCommandLine() => RunOriginalCredits(false);

        public static void RunOriginalPrefaceFromCommandLine() => RunOriginalCredits(true);

        private static void RunOriginalCredits(bool preface)
        {
            RunPlaybackFromCommandLine();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Travel credit rendering requires graphics.");
            var output = Path.GetFullPath("build/travel-staff-roll-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            var previousSave = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            var previousOptions = EditorSettings.enterPlayModeOptions;
            var previousEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            var previousRate = Application.targetFrameRate;
            var previousVsync = QualitySettings.vSyncCount;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();

            var cases = preface ? new[] { ("k151", 95, 0), ("a152", 122, 0) } :
                new[] { ("t061", 45, 201), ("k151", 95, 0), ("a152", 122, 0) };
            LovePlusDemoBootstrap host = null;
            ScenarioRuntimeDriver driver = null;
            var index = 0;
            var captured = false;
            var waiting = false;
            var released = false;
            var prefaceCaptured = false;
            var prefaceWaited = false;
            var autoAdvances = 0;
            var stopping = false;
            Exception failure = null;
            var deadline = 0.0;
            T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Private).GetValue(host);
            object Call(string method, params object[] arguments) =>
                typeof(LovePlusDemoBootstrap).GetMethod(method, Private).Invoke(host, arguments);
            void Stop(Exception error = null)
            {
                if (stopping) return;
                stopping = true;
                failure = error;
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
            }
            void StateChanged(PlayModeStateChange state)
            {
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    deadline = EditorApplication.timeSinceStartup + 600;
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode && stopping)
                {
                    EditorApplication.playModeStateChanged -= StateChanged;
                    Application.logMessageReceived -= OnLog;
                    EditorApplication.UnlockReloadAssemblies();
                    AssetDatabase.AllowAutoRefresh();
                    EditorSettings.enterPlayModeOptions = previousOptions;
                    EditorSettings.enterPlayModeOptionsEnabled = previousEnabled;
                    Application.targetFrameRate = previousRate;
                    QualitySettings.vSyncCount = previousVsync;
                    Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousSave);
                    if (failure != null) Debug.LogException(failure);
                    else Debug.Log((preface ? "LOVEPLUS_TRAVEL_PREFACE_AND_CREDITS_OK " :
                        "LOVEPLUS_TRAVEL_STAFF_ROLL_ORIGINAL_CREDITS_OK ") + output);
                    EditorApplication.Exit(failure == null ? 0 : 1);
                }
            }
            void OnLog(string message, string stack, LogType type)
            {
                if (!stopping && (type == LogType.Exception || type == LogType.Assert))
                    failure ??= new InvalidOperationException(message + "\n" + stack);
            }
            void Tick()
            {
                try
                {
                    if (failure != null) { Stop(failure); return; }
                    if (EditorApplication.timeSinceStartup > deadline)
                        throw new TimeoutException("Travel credits timed out at route " + index);
                    if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                    if (host == null || !Get<bool>("demoInitialized")) return;
                    if (driver == null)
                    {
                        Call("SetPrimaryPanelsInactive", false);
                        Get<GameObject>("titleRoot").SetActive(false);
                        Get<GameObject>("fullBleedBackdrop").SetActive(false);
                        var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                        background.SetBackgroundVisible(true);
                        Require((bool)Call("EnsureScriptBankCatalogLoaded"), "Original travel scripts are unavailable.");
                        // Six exact ARM frame sequences are checked above. Use a
                        // higher editor frame rate for the three rendered journeys.
                        Application.targetFrameRate = 240;
                        QualitySettings.vSyncCount = 0;
                        var screen = Get<UnityScenarioScreenSink>("screenPresentation");
                        screen.Fade(true, 0, 1);
                        var barrier = Get<ScenarioAllPresentationBarrier>("allPresentationBarrier") ??
                            new ScenarioAllPresentationBarrier();
                        typeof(LovePlusDemoBootstrap).GetField("allPresentationBarrier", Private).SetValue(host, barrier);
                        var sink = Get<UnityScenarioPresentationSink>("scenarioPresentation");
                        var commands = LovePlusNativeCommands.CreateDefault(sink,
                            background: background,
                            camera: Get<LovePlusCameraPresentationController>("cameraPresentation"),
                            audio: Get<UnityScenarioAudioSink>("audioPresentation"), screen: screen,
                            createAllWaitTicket: () => (ScenarioAsyncTicket)Call("CreateScenarioAllWaitTicket"));
                        driver = host.gameObject.AddComponent<ScenarioRuntimeDriver>();
                        typeof(LovePlusDemoBootstrap).GetField("scenarioDriver", Private).SetValue(host, driver);
                        var (script, objectIndex, selector) = cases[index];
                        var catalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
                        var original = LovePlusScenarioPlayerLoader.Load(Get<LovePlusContentScanResult>("scriptBankScan"),
                            catalog, catalog.RequireEntry("script/" + script), objectIndex, selector);
                        var block = original.ScenarioObject.blocks.Single(b => b.operations.Any(o => o.function_id == 1130));
                        var prefix = block.operations.TakeWhile(o => o.function_id != 1130);
                        var operations = new[] { prefix.Last(o => o.function_id == 26), prefix.Last(o => o.function_id == 55),
                            prefix.Last(o => o.function_id == 1171),
                            LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Call(1) }.Concat(
                            block.operations.SkipWhile(o => o.function_id != 1130).TakeWhile(o => o.function_id != 1131)
                            .Append(block.operations.Single(o => o.function_id == 1131))).ToArray();
                        Require(operations.All(o => o.op == "call_native") &&
                            operations.SelectMany(o => o.arguments).All(a => a.value.kind == "constant"),
                            "Original credits span is no longer a constant-argument sequence.");
                        var program = LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(operations);
                        var resolver = new ScenarioScriptCatalog();
                        if (preface)
                        {
                            var opening = original.Document.RequireObject(objectIndex - 1);
                            program = PrepareOriginalPreface(opening, original.ScenarioObject, operations, resolver);
                            screen.Fade(false, 0, 1);
                        }
                        driver.Initialize(new ScenarioGameState(), commands, preface ?
                            new SceneDataPresentationDispatchHandler(original.Presentations, sink) : null, resolver,
                            new ScenarioTicketCompletionSet(screen, barrier));
                        Call("ConfigureTravelStaffRoll", commands);
                        driver.Runtime.RejectGenericPortableCommands = true;
                        driver.Runtime.NativeCommandExecuted += (context, _) =>
                        {
                            if (context.Operation.function_id == 1132) waiting = true;
                            if (context.Operation.function_id == 1131)
                            {
                                Require(screen.OverlayAlpha == 1f && !screen.IsFading,
                                    "Original release ran before the fade was covered.");
                                released = true;
                            }
                        };
                        driver.Runtime.ExecutionResumed += (ticket, _) =>
                        {
                            if (ticket.Kind == ScenarioTicketKind.Dialogue && sink.ForceAutoMessage) autoAdvances++;
                        };
                        driver.StartScenario(program);
                        return;
                    }
                    var runtime = driver.Runtime;
                    if (runtime.Status == ScenarioRuntimeStatus.Faulted)
                        throw new InvalidOperationException("Original travel credits VM faulted.", runtime.Error);
                    var credits = Get<LovePlusTravelStaffRoll>("loverTravelCredits");
                    var prefaceView = Get<LovePlusCapsuleStaffRoll>("loverTravelPreface");
                    if (preface && !prefaceCaptured && prefaceView.VisibleModeForCapture() == 2 &&
                        runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    {
                        LovePlusScenarioCapture.Capture(host, output, cases[index].Item1 + "-preface", 576, 1024);
                        prefaceCaptured = true;
                    }
                    if (preface && runtime.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation &&
                        runtime.RegisteredAsyncCommands.Contains(501u)) prefaceWaited = true;
                    var view = Get<RectTransform>("scenarioArtworkRoot").Find("Travel Staff Roll");
                    if (waiting && !captured && view != null &&
                        view.GetComponentsInChildren<Text>().Any(label => label.text.Contains("\n") &&
                            Mathf.Abs(((RectTransform)label.transform.parent).anchoredPosition.y) < view.GetComponent<RectTransform>().rect.height / 3f))
                    {
                        Require(credits.IsPending(runtime) && runtime.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation,
                            "The original 1132 did not wait for the visible credits.");
                        var background = host.GetComponent<LovePlusDynamicBackgroundPresentationController>();
                        Require(background.IsReady && background.CurrentScene?.BackgroundId == 25003u + index + (preface ? 1u : 0u) &&
                            background.LoadedPartCount == 4 && background.MovingDistance > 0,
                            "Original travel credits did not display their own moving background.");
                        LovePlusScenarioCapture.Capture(host, output, cases[index].Item1, 576, 1024);
                        var pixels = new Texture2D(2, 2);
                        try
                        {
                            Require(pixels.LoadImage(File.ReadAllBytes(Path.Combine(output, cases[index].Item1 + ".png"))) &&
                                pixels.GetPixels32().Count(pixel => Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) -
                                    Math.Min(pixel.r, Math.Min(pixel.g, pixel.b)) > 16) > 500,
                                "The travel credits screenshot contains no visible colored background.");
                        }
                        finally { UnityEngine.Object.Destroy(pixels); }
                        captured = true;
                    }
                    if (runtime.Status != ScenarioRuntimeStatus.Completed) return;
                    Require(waiting && captured && released && !credits.IsPending(runtime) &&
                        (view == null || !view.gameObject.activeSelf), "Original credits did not complete and retire.");
                    if (preface)
                        Require(prefaceCaptured && prefaceWaited && autoAdvances > 0 &&
                            !Get<UnityScenarioPresentationSink>("scenarioPresentation").ForceAutoMessage &&
                            Get<RectTransform>("scenarioArtworkRoot").Find("Travel Preface") == null,
                            "The original preface did not overlap auto dialogue, wait and retire before credits.");
                    Call("RetireTravelCredits");
                    UnityEngine.Object.Destroy(driver);
                    typeof(LovePlusDemoBootstrap).GetField("scenarioDriver", Private).SetValue(host, null);
                    driver = null;
                    waiting = captured = released = false;
                    prefaceCaptured = prefaceWaited = false;
                    autoAdvances = 0;
                    index++;
                    if (index == cases.Length) Stop();
                }
                catch (Exception error) { Stop(error); }
            }

            EditorApplication.playModeStateChanged += StateChanged;
            Application.logMessageReceived += OnLog;
            EditorApplication.isPlaying = true;
        }

        private static ScenarioObjectIr PrepareOriginalPreface(ScenarioObjectIr opening, ScenarioObjectIr ending,
            ScenarioOperation[] credits, ScenarioScriptCatalog resolver)
        {
            var openingBlock = opening.blocks.Single(b => b.operations.Any(o => o.function_id == 498)).operations;
            var openingOps = openingBlock.SkipWhile(o => o.function_id != 498)
                .Where(o => o.function_id is 498 or 1056 || o.op == "dispatch_id");
            var endingCall = openingBlock.Single(o => o.op == "dispatch_token64" &&
                o.target_route_high == ending.route.dispatch_route_high && o.target_route_low == ending.route.dispatch_route_low);
            var first = LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(
                openingOps.Prepend(openingBlock.TakeWhile(o => o.function_id != 498).Last(o => o.function_id == 55))
                    .Append(endingCall).ToArray());
            first.route = opening.route;

            var endingBlock = ending.blocks.Single(b => b.operations.Any(o => o.function_id == 501)).operations;
            var closingOps = endingBlock.TakeWhile(o => o.function_id != 501).Where(o => o.op == "dispatch_id")
                .Concat(endingBlock.SkipWhile(o => o.function_id != 501).TakeWhile(o => o.function_id != 1056))
                .Append(endingBlock.First(o => o.function_id == 1056)).Concat(credits);
            var second = LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(closingOps.ToArray());
            second.route = ending.route;
            resolver.Add(second);
            return first;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
