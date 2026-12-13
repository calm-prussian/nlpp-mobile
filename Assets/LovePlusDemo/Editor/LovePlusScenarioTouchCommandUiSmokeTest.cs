using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioTouchCommandUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap host;
        private static IEnumerator proof;
        private static string output, oldRoot, failure;
        private static int lastFrame, checks;
        private static double deadline;
        private static bool ending;

        private static T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Private).GetValue(host);
        private static void Set(string field, object value) => typeof(LovePlusDemoBootstrap).GetField(field, Private).SetValue(host, value);
        private static object Call(string name, params object[] arguments)
        {
            var method = typeof(LovePlusDemoBootstrap).GetMethod(name, Private);
            return method.Invoke(host, method.GetParameters().Select((parameter, index) =>
                index < arguments.Length ? arguments[index] : parameter.DefaultValue).ToArray());
        }

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("LOVEPLUS_TOUCH_CAPTURE_ROOT") ??
                "build/touch-freetime-interrupt-command-completion-20261118", "graphics-" + DateTime.UtcNow.ToString("HHmmss")));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            host = null; proof = null; failure = null; ending = false; lastFrame = -1; checks = 0;
            deadline = EditorApplication.timeSinceStartup + 360;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorApplication.playModeStateChanged += State;
            EditorApplication.isPlaying = true;
        }

        private static void State(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.update += Tick;
            if (state != PlayModeStateChange.EnteredEditMode || !ending) return;
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= State;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, checks, scope = "real scene HUD, original t900 fragment, controlled Process and camera view" }, Formatting.Indented));
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void Tick()
        {
            try
            {
                Need(EditorApplication.timeSinceStartup < deadline, "Scenario touch graphics timed out.", false);
                if (lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                host ??= UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || proof == null && (!Get<bool>("demoInitialized") ||
                    Get<LovePlusStartupSequenceController>("startupSequence").IsLoading)) return;
                proof ??= RunProof();
                if (proof.MoveNext()) return;
            }
            catch (Exception error) { failure = error.ToString(); Debug.LogError(error); }
            ending = true;
            EditorApplication.isPlaying = false;
        }

        private static IEnumerator RunProof()
        {
            Call("StopOriginalScenario", true);
            Call("SetPrimaryPanelsInactive");
            var canvas = Get<Canvas>("canvas");
            var oldMode = canvas.renderMode;
            var oldCamera = canvas.worldCamera;
            var renderObject = new GameObject("Touch HUD render camera", typeof(Camera));
            var renderCamera = renderObject.GetComponent<Camera>();
            var target = new RenderTexture(720, 1592, 24);
            renderCamera.targetTexture = target; renderCamera.enabled = false;
            renderCamera.transform.position = new Vector3(0, 0, -10);
            renderCamera.clearFlags = CameraClearFlags.SolidColor;
            renderCamera.backgroundColor = new Color(.12f, .16f, .22f);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = renderCamera; canvas.planeDistance = 1;
            var originalDriver = Get<ScenarioRuntimeDriver>("scenarioDriver");
            var originalState = Get<ScenarioGameState>("activeScenarioState");
            var driverObject = new GameObject("Original touch fragment driver");
            var driver = driverObject.AddComponent<ScenarioRuntimeDriver>();
            driver.enabled = false;
            var sink = Get<UnityScenarioTouchSink>("touchPresentation");
            var hint = Get<LovePlusScenarioTouchHint>("scenarioTouchHint");
            var game = new ScenarioGameState();
            LovePlusCameraWork.InitializeNewPlayer(game);
            var camera = new LovePlusPhotographySession(game);
            uint? observed = null;
            try
            {
                Set("scenarioDriver", driver); Set("activeScenarioState", game); Set("scenarioSessionActive", true);
                var barrier = (ScenarioAllPresentationBarrier)typeof(LovePlusDemoBootstrap)
                    .GetProperty("AllPresentationBarrier", Private).GetValue(host);
                var commands = LovePlusNativeCommands.CreateDefault(null, touch: sink,
                    createAllWaitTicket: () => (ScenarioAsyncTicket)Call("CreateScenarioAllWaitTicket"),
                    createRegisteredTouchWaitTicket: ticket => (ScenarioAsyncTicket)Call("CreateRegisteredSceneTouchWait", ticket));
                driver.Initialize(game, commands);
                driver.Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                driver.Runtime.NativeCommandExecuted += (context, result) =>
                { if (context.Operation.function_id == 213) observed = result.ReturnValue; };
                Need(driver.StartScenario(FormalTouchCaller()) == ScenarioRuntimeStatus.Suspended && hint.IsVisible,
                    "Original t900/16 did not suspend with the production handshake visible.");
                yield return null;
                var image = hint.HandshakeImage;
                Need(image.sprite == LovePlusStoryFooterArt.LoadSprite("main_left_icon_handshake") &&
                    !image.raycastTarget && image.sprite.rect.width > 28,
                    "The HUD did not load the approved high-resolution handshake art.");
                Capture("handshake-visible");
                var wait = driver.Runtime.PendingTicket;
                Need(!barrier.IsComplete(wait), "The registered touch wait completed without input.");
                var pointer = Get<Camera>("worldCamera").pixelRect;
                sink.FeedEditorPointerBegan(new Vector2(pointer.xMax + 200, pointer.yMax + 200));
                Need(barrier.IsComplete(wait) && !hint.IsVisible, "Accepted background input did not hide the actual HUD.");
                Need(driver.ResumePending() == ScenarioRuntimeStatus.Completed && observed == 3,
                    "Original t900's213 did not receive the real collision result.");
                Capture("handshake-hidden");
                VerifyVisiblePixels();

                observed = null;
                Need(driver.StartScenario(FormalTouchCaller()) == ScenarioRuntimeStatus.Suspended,
                    "Replacement root did not admit another actual touch wait.");
                wait = driver.Runtime.PendingTicket;
                var shared = UnityScenarioGyroInputSource.AcquireCameraUiOwner();
                camera.BindNativeGyroOwner(shared);
                camera.OpenStoryView(0);
                camera.MarkPresentationReady();
                Need(camera.BlocksScriptTouch && shared.OriginalControlCategory == 4,
                    "The real rendered camera did not establish its input mask.");
                var until = Time.realtimeSinceStartupAsDouble + 5.1;
                while (Time.realtimeSinceStartupAsDouble < until)
                {
                    sink.FeedEditorPointerBegan(new Vector2(pointer.center.x, pointer.center.y));
                    Need(!barrier.IsComplete(wait), "A masked pointer or elapsed camera time ended the script wait.", false);
                    yield return null;
                }
                Need(!hint.IsVisible && sink.GetLastTouchStatus(driver.Runtime) == 0,
                    "Camera ownership did not suppress the handshake and retain the pending result.");
                camera.CloseStoryView();
                Need(!barrier.IsComplete(wait) && hint.IsVisible,
                    "Closing the viewfinder consumed its suspended touch budget.");
                sink.FeedEditorPointerBegan(new Vector2(pointer.xMax + 200, pointer.yMax + 200));
                Need(barrier.IsComplete(wait) && driver.ResumePending() == ScenarioRuntimeStatus.Completed && observed == 3,
                    "Touch did not resume after the actual camera released input.");
                Need(!hint.IsVisible, "Completed script retained the handshake.");
                Debug.Log("LOVEPLUS_SCENARIO_TOUCH_UI_OK checks=" + checks + " actual HUD/formal t900/MCB/camera mask/return");
            }
            finally
            {
                sink.CancelPendingTouches(); camera.CloseStoryView(); camera.RetireNativeGyroOwner();
                Set("scenarioDriver", originalDriver); Set("activeScenarioState", originalState); Set("scenarioSessionActive", false);
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera;
                UnityEngine.Object.Destroy(driverObject); UnityEngine.Object.Destroy(renderObject);
                target.Release(); UnityEngine.Object.Destroy(target);
            }
        }

        private static ScenarioObjectIr FormalTouchCaller()
        {
            using var input = File.OpenRead("build/LovePlusContent/v1/scenarios/script/t900.scenario.json.gz");
            using var compressed = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(compressed);
            var original = ScenarioIrDocument.FromJson(reader.ReadToEnd()).RequireObject(16);
            var block = original.blocks.Single(b => b.operations.Any(o => o.op == "call_native" && o.function_id == 212));
            var calls = block.operations.SkipWhile(o => o.function_id != 212).Take(3).ToArray();
            Need(calls.Select(c => c.function_id).SequenceEqual(new long[] { 212, 1, 213 }), "Formal touch call sequence changed.");
            return NativeAsyncRegistrationSmokeTest.Program(calls);
        }

        private static void Capture(string name)
        {
            LovePlusScenarioCapture.Capture(host, output, name, 720, 1592,
                inspect: _ => Get<LovePlusScenarioTouchHint>("scenarioTouchHint").SendMessage("LateUpdate"));
        }

        private static void VerifyVisiblePixels()
        {
            var visible = new Texture2D(2, 2);
            var hidden = new Texture2D(2, 2);
            try
            {
                visible.LoadImage(File.ReadAllBytes(Path.Combine(output, "handshake-visible.png")));
                hidden.LoadImage(File.ReadAllBytes(Path.Combine(output, "handshake-hidden.png")));
                Need(visible.GetPixels32().Zip(hidden.GetPixels32(), (left, right) => !left.Equals(right)).Count(value => value) > 100,
                    "The actual rendered handshake did not change any visible pixels.");
            }
            finally { UnityEngine.Object.Destroy(visible); UnityEngine.Object.Destroy(hidden); }
        }

        private static void Need(bool value, string message, bool count = true)
        {
            if (!value) throw new InvalidOperationException(message);
            if (count) checks++;
        }
    }
}
