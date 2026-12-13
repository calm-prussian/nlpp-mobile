using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCallingNamePageSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string folder;
        private static int checks, result;
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;

        public static void RunFromCommandLine()
        {
            folder = Path.GetFullPath("build/calling-name-pages-20261105/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(folder); checks = 0; result = 1;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }

        private static async void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= Changed;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(result); return;
            }
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            Exception failure = null;
            try
            {
                using (var fixture = new Fixture(14))
                {
                    fixture.Start();
                    Need(fixture.Page.GetComponentsInChildren<LovePlusChoiceButton>().Length == 6 &&
                        fixture.Page.GetComponent<UnityEngine.UI.Image>().color.a == 0 &&
                        fixture.Page.GetComponentInChildren<ScrollRect>() != null,
                        "Native selection did not reuse the spacious scrollable, transparent choice surface.");
                    fixture.Capture("first-page");
                    var oldNext = fixture.Navigation("下一页").onClick;
                    var oldChoice = fixture.Choice(1).onClick;
                    oldNext.Invoke();
                    var second = fixture.Page;
                    Need(fixture.Choice(7) != null, "Current Next failed to show the second page.");
                    oldChoice.Invoke();
                    Need(fixture.Driver.Runtime.Status == ScenarioRuntimeStatus.Suspended && fixture.Page == second,
                        "Retired calling-name page selected a value or closed the current page.");
                    oldNext.Invoke();
                    Need(fixture.Page == second, "Retired Next rebuilt the current name page.");
                    fixture.Capture("second-page");
                    var oldBack = fixture.Navigation("上一页").onClick;
                    fixture.Navigation("下一页").onClick.Invoke();
                    var last = fixture.Page;
                    oldBack.Invoke();
                    Need(fixture.Page == last, "Retired Previous changed the current name page.");
                    last.SetActive(false);
                    fixture.Choice(14).onClick.Invoke();
                    Need(fixture.Page == last && fixture.Driver.Runtime.Status == ScenarioRuntimeStatus.Suspended,
                        "Hidden name page accepted a selection.");
                    last.SetActive(true);
                    fixture.Capture("last-page");
                    var finish = fixture.Choice(14).onClick;
                    finish.Invoke(); finish.Invoke(); oldNext.Invoke(); oldBack.Invoke();
                    fixture.VerifyCompleted(14);
                    await Task.Yield();
                    oldChoice.Invoke(); oldNext.Invoke(); oldBack.Invoke(); finish.Invoke();
                    fixture.VerifyCompleted(14);
                }
                foreach (var count in new[] { 1, 6, 7, 32 })
                {
                    using var fixture = new Fixture(count); fixture.Start();
                    while (fixture.Page.GetComponentsInChildren<Button>().Any(b => b.name == "下一页"))
                        fixture.Navigation("下一页").onClick.Invoke();
                    fixture.Choice(count).onClick.Invoke(); fixture.VerifyCompleted(count);
                }
                using (var fixture = new Fixture(14))
                {
                    fixture.Start();
                    var page = fixture.Page; var oldNext = fixture.Navigation("下一页").onClick;
                    var oldChoice = fixture.Choice(1).onClick;
                    fixture.ReplaceDriver();
                    oldNext.Invoke(); oldChoice.Invoke();
                    Need(fixture.Page == page && fixture.Foreign.Runtime.Status == ScenarioRuntimeStatus.Suspended,
                        "Retired VM callback reopened a name page or completed another VM.");
                }
                using (var fixture = new Fixture(14, twoTickets: true))
                {
                    fixture.Start(); var page = fixture.Page; var oldNext = fixture.Navigation("下一页").onClick;
                    var oldChoice = fixture.Choice(1).onClick;
                    fixture.Driver.ResumePending(1); //Explicitly preserve the page while the VM moves to a different ticket.
                    var ticket = fixture.Driver.Runtime.PendingTicket;
                    oldNext.Invoke(); oldChoice.Invoke();
                    Need(fixture.Page == page && ReferenceEquals(ticket, fixture.Driver.Runtime.PendingTicket) &&
                        ticket.Label == "next independent wait", "Old ticket callback changed the next wait/page.");
                }
                using (var fixture = new Fixture(7))
                {
                    fixture.Start(); var oldNext = fixture.Navigation("下一页").onClick;
                    UnityEngine.Object.DestroyImmediate(fixture.Canvas.gameObject);
                    oldNext.Invoke();
                    Need(fixture.Driver.Runtime.Status == ScenarioRuntimeStatus.Suspended,
                        "Destroyed name page completed its still-pending VM.");
                }
                result = 0;
                Debug.Log("LOVEPLUS_CALLING_NAME_PAGES_OK checks=" + checks + " stale-page/VM/ticket/hidden/destroyed/one-based/result-isolation output=" + folder);
            }
            catch (Exception error) { failure = error; Debug.LogException(error); }
            finally
            {
                File.WriteAllText(Path.Combine(folder, "result.json"), JsonConvert.SerializeObject(new
                { passed = result == 0, checks, failure = failure?.ToString(),
                    scope = "Real Bootstrap name-menu producer, buttons and driver. Explicit1/6/7/14/32-row menu/VM fixtures, no original candidate selection or natural gameplay claim. Current UI captures at two portrait heights; no layout/art replacement, Android or player save." }, Formatting.Indented));
                EditorApplication.isPlaying = false;
            }
        }

        private sealed class Fixture : IDisposable
        {
            public readonly GameObject HostRoot;
            public readonly LovePlusDemoBootstrap Host;
            public readonly Canvas Canvas;
            public readonly ScenarioRuntimeDriver Driver;
            public ScenarioRuntimeDriver Foreign;
            private readonly GameObject cameraRoot;
            private readonly ScenarioGameState state = new ScenarioGameState();
            private readonly int count;
            private readonly bool twoTickets;
            private int completions;
            private readonly string before;
            public GameObject Page => (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverDateMenu", Private).GetValue(Host);
            public Fixture(int count, bool twoTickets = false)
            {
                this.count = count; this.twoTickets = twoTickets;
                HostRoot = new GameObject("Name host"); HostRoot.SetActive(false);
                Host = HostRoot.AddComponent<LovePlusDemoBootstrap>();
                var ui = new GameObject("Actual shared menu canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                Canvas = ui.GetComponent<Canvas>(); Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scale = ui.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scale.referenceResolution = new Vector2(268, 430);
                Set("safeAreaRoot", (RectTransform)ui.transform); Set("canvas", Canvas);
                Set("uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                cameraRoot = new GameObject("Empty diagnostic world", typeof(Camera), typeof(LovePlusCameraPresentationController));
                var camera = cameraRoot.GetComponent<Camera>(); camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white;
                Set("worldCamera", camera); Set("cameraPresentation", cameraRoot.GetComponent<LovePlusCameraPresentationController>());
                state.WriteGlobal(0, 0x12345678); before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Driver = HostRoot.AddComponent<ScenarioRuntimeDriver>();
                var commands = new NativeCommandRegistry();
                commands.Register(959, _ => (ScenarioCommandResult)typeof(LovePlusDemoBootstrap)
                    .GetMethod("ShowLoverCallingNameSelection", Private).Invoke(Host, new object[]
                    { 959u, count, (Func<int,string>)(i => "可选称呼 " + i), "选择称呼", "Date Name Choice ",
                        ScenarioResumeValueBinding.ArgumentSlot0 }));
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "next independent wait")));
                Driver.Initialize(state, commands); Driver.Completed += _ => completions++;
                Set("scenarioDriver", Driver);
            }
            public void Start() { Need(Driver.StartScenario(Program(twoTickets)) == ScenarioRuntimeStatus.Suspended && Page != null,
                "Actual name menu did not publish before its native suspension."); }
            public Button Choice(int number) => Page.GetComponentsInChildren<Button>().Single(b => b.name == "Date Name Choice " + number);
            public Button Navigation(string title) => Page.GetComponentsInChildren<Button>().Single(b => b.name == title);
            public void ReplaceDriver()
            {
                Foreign = HostRoot.AddComponent<ScenarioRuntimeDriver>(); var commands = new NativeCommandRegistry();
                commands.Register(959, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "foreign wait")));
                Foreign.Initialize(new ScenarioGameState(), commands); Foreign.StartScenario(Program(false)); Set("scenarioDriver", Foreign);
            }
            public void VerifyCompleted(int value)
            {
                Need(Driver.Runtime.Status == ScenarioRuntimeStatus.Completed && Driver.Runtime.ReturnValue == 0 && completions == 1 && Page == null,
                    "Current name selection changed native argc or completed more than once.");
                Need(Driver.Runtime.CaptureDebugSnapshot().arguments.Single(a => a.slot == 0).value == value &&
                    JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Menu wrote global/player state or lost argument0.");
            }
            public void Capture(string name)
            {
                foreach (var height in new[] {1280, 1592}) LovePlusScenarioCapture.Capture(Host, folder, name + "-" + height, 720, height);
            }
            private void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(Host, value);
            public void Dispose()
            {
                if (Canvas != null) UnityEngine.Object.DestroyImmediate(Canvas.gameObject);
                UnityEngine.Object.DestroyImmediate(cameraRoot); UnityEngine.Object.DestroyImmediate(HostRoot);
            }
        }

        private static ScenarioObjectIr Program(bool twoTickets)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = twoTickets ? 10 : 0 };
            ScenarioOperation Call(int native, int offset) => new ScenarioOperation { op = "call_native", function_id = native,
                argument_count = 0, source_offsets = new[] { offset }, arguments = Array.Empty<ScenarioArgument>() };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = twoTickets ? new[] { Call(959,0), Call(65000,10) } : new[] { Call(959,0) },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
