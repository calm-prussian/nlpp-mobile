using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTutorialPopupUiSmokeTest
    {
        private sealed class Completion : IScenarioTicketCompletionSource
        {
            public LovePlusTutorialPopupSession Owner;
            public bool IsComplete(ScenarioAsyncTicket ticket) => !Owner.PollBusy();
        }
        private static readonly ushort[] Buttons = { 1, 2, 2, 6, 1, 6, 1, 1, 1 };
        private static readonly int[] Images = { -1, -1, -1, 0, 35, 43, 0, 0, -1 };
        private static readonly uint[] Results = { 1, 1, 2, 1, 1, 1, 1, 1, 1 };
        private static Canvas canvas;
        private static LovePlusTutorialPopupPanel panel;
        private static ScenarioRuntimeDriver driver;
        private static LovePlusTutorialPopupSession owner;
        private static LovePlusGuideState guide;
        private static bool current, stopping, previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static int index, stage, checks;
        private static double deadline;
        private static string output;
        private static Exception failure;
        private static Button.ButtonClickedEvent retiredEvent;
        private static readonly List<uint> sounds = new List<uint>();

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath("build/tutorial-popup-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            index = stage = checks = 0; stopping = false; failure = null;
            retiredEvent = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                try
                {
                var node = new GameObject("Tutorial Popup UI Fixture", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = node.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = node.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(320, 568); scaler.matchWidthOrHeight = 1;
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                var font = Resources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                var texts = LovePlusFriendMailTextCatalog.LoadFromResources();
                panel = node.AddComponent<LovePlusTutorialPopupPanel>();
                sounds.Clear();
                panel.Initialize(canvas.transform, font, value => texts.Resolve(0x1900, value), sounds.Add);
                VerifyHostFaultLifetime();
                deadline = EditorApplication.timeSinceStartup + 120;
                EditorApplication.update += Tick;
                }
                catch (Exception error) { failure = error; Finish(); }
            }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= Changed;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                if (failure != null) { Debug.LogException(failure); EditorApplication.Exit(1); }
                else { Debug.Log("LOVEPLUS_TUTORIAL_POPUP_UI_OK checks=" + checks + " captures=26 output=" + output); EditorApplication.Exit(0); }
            }
        }

        private static void Tick()
        {
            try
            {
                Need(EditorApplication.timeSinceStartup < deadline, "Tutorial UI timed out.", count: false);
                if (stage == 0) BeginCase();
                else if (stage == 1)
                {
                    Need(driver.Runtime.Status == ScenarioRuntimeStatus.Suspended && owner.PollBusy() && panel.IsVisible,
                        "1021→native1 did not wait on its actual view.", count: false);
                    if (!panel.CanSelect) return;
                    Capture("case" + index + "-1280", 720, 1280);
                    Capture("case" + index + "-1600", 720, 1600);
                    VerifyBodyFits();
                    var button = canvas.GetComponentsInChildren<Button>().Single(value =>
                        value.name == (Buttons[index] == 2 ? Results[index] == 1 ? "Tutorial Yes" : "Tutorial No" :
                            Buttons[index] == 6 ? "Tutorial Next" : "Tutorial OK"));
                    retiredEvent?.Invoke();
                    Need(!owner.Visible.Closing, "A retired page button answered the new page.");
                    retiredEvent = button.onClick;
                    var position = ((RectTransform)button.transform).anchoredPosition;
                    var normal = button.GetComponent<RawImage>().texture;
                    var soundCount = sounds.Count;
                    var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    if (index == 7)
                    {
                        Need(driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && !panel.IsVisible &&
                            driver.Runtime.GameState.ReadGlobal(0) == 99 && guide.HasSeenTutorial(268),
                            "An asynchronous sound failure left a popup/ticket active or published an answer.");
                        owner.Dispose(); driver.enabled = false; UnityEngine.Object.Destroy(driver);
                        index++; stage = 0; return;
                    }
                    Need(((RectTransform)button.transform).anchoredPosition == position + new Vector2(2, -2) &&
                        button.GetComponent<RawImage>().texture != normal && sounds.Count == soundCount + 1 &&
                        sounds.Last() == 0x01000319, "Original press offset, texture or sound differs.");
                    Capture("case" + index + "-pressed", 720, 1280);
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                    Need(((RectTransform)button.transform).anchoredPosition == position &&
                        button.GetComponent<RawImage>().texture == normal && sounds.Count == soundCount + 1,
                        "Release did not restore the normal pane, or played another sound.");
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    Need(owner.Visible.Closing && owner.PollBusy() && driver.Runtime.Status == ScenarioRuntimeStatus.Suspended &&
                        driver.Runtime.GameState.ReadGlobal(0) == 99, "A button completed the VM before closing finished.");
                    button.onClick.Invoke();
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    Need(sounds.Count == soundCount + 2 && sounds.Last() == 0x0100031a &&
                        owner.PollBusy() && !panel.CanSelect,
                        "Closing accepted duplicate button input or another sound.");
                    if (index == 6)
                    {
                        driver.enabled = false;
                        current = false; owner.Dispose(); panel.HideImmediately();
                        retiredEvent.Invoke();
                        Need(guide.HasSeenTutorial(268) && !panel.IsVisible && driver.Runtime.GameState.ReadGlobal(0) == 99,
                            "Cancelling the scene changed Guide history or published a stale answer.");
                        UnityEngine.Object.Destroy(driver); index++; stage = 0; return;
                    }
                    stage = 2;
                }
                else if (stage == 2 && driver.Runtime.Status == ScenarioRuntimeStatus.Completed)
                {
                    Need(!panel.IsVisible && driver.Runtime.ReturnValue == 2 && driver.Runtime.GameState.ReadGlobal(0) == Results[index],
                        "The close did not preserve native1 arity and the separate popup answer.");
                    driver.Runtime.GameState.WriteGlobal(0, 73);
                    Need(driver.StartScenario(TutorialPopupSmokeTest.Program(Arguments())) == ScenarioRuntimeStatus.Completed &&
                        driver.Runtime.GameState.ReadGlobal(0) == 73 && !panel.IsVisible,
                        "A seen tutorial reopened or republished its previous result.");
                    driver.enabled = false; UnityEngine.Object.Destroy(driver);
                    owner.Dispose(); index++; stage = 0;
                }
                else if (driver.Runtime.Status == ScenarioRuntimeStatus.Faulted)
                {
                    Need(index == 8 && !panel.IsVisible && guide.HasSeenTutorial(268) &&
                        driver.Runtime.GameState.ReadGlobal(0) == 99 &&
                        driver.Runtime.Error is IOException, "A closing callback failure lost its original fault or leaked the view.");
                    Finish();
                }
            }
            catch (Exception error) { failure = error; Finish(); }
        }

        private static uint[] Arguments() => new uint[] { Buttons[index], unchecked((uint)Images[index]),
            index == 3 ? 2u : index == 5 ? 9u : 1u, index is 4 or 5 ? 35u : 32u };

        private static void VerifyHostFaultLifetime()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var folder = Path.Combine(Path.GetTempPath(), "tutorial-popup-host-" + Guid.NewGuid().ToString("N"));
            var holder = new GameObject("Tutorial popup Bootstrap fixture"); holder.SetActive(false);
            var host = holder.AddComponent<LovePlusDemoBootstrap>();
            var hostDriver = holder.AddComponent<ScenarioRuntimeDriver>();
            var presentation = holder.AddComponent<UnityScenarioPresentationSink>();
            var slot = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder));
            slot.StoryMode.BeginOpening();
            void Set(string field, object value) => typeof(LovePlusDemoBootstrap).GetField(field, flags).SetValue(host, value);
            object Get(string field) => typeof(LovePlusDemoBootstrap).GetField(field, flags).GetValue(host);
            void Invoke(string method, params object[] values) =>
                typeof(LovePlusDemoBootstrap).GetMethod(method, flags).Invoke(host, values);
            var barrier = new ScenarioAllPresentationBarrier(() =>
                throw new InvalidOperationException("Tutorial wait polled unrelated presentation."));
            Set("scenarioDriver", hostDriver); Set("persistentSession", slot);
            Set("scenarioPresentation", presentation);
            Set("tutorialPopupPanel", panel); Set("allPresentationBarrier", barrier);
            try
            {
                ScenarioRuntime Start(uint item)
                {
                    //Scene replacement uses a new driver; Initialize correctly
                    //rejects resetting an existing suspended VM.
                    if (hostDriver.Runtime != null)
                    {
                        hostDriver = holder.AddComponent<ScenarioRuntimeDriver>();
                        Set("scenarioDriver", hostDriver);
                    }
                    var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () =>
                        (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicket", flags)
                            .Invoke(host, null));
                    hostDriver.Initialize(slot.ScenarioState, commands, completionSource: barrier);
                    Invoke("ConfigureTutorialPopup", commands);
                    Need(hostDriver.StartScenario(TutorialPopupSmokeTest.Program(new uint[] { 1, uint.MaxValue, item, 32 })) ==
                        ScenarioRuntimeStatus.Suspended && panel.IsVisible &&
                        !barrier.IsComplete(hostDriver.Runtime.PendingTicket), "Bootstrap did not wait on its slot's popup: " + hostDriver.Runtime.Error);
                    Need(slot.Guide.HasSeenTutorial(267 + (int)item), "Bootstrap did not use the actual persistent Guide.");
                    return hostDriver.Runtime;
                }

                var first = Start(1);
                var request = ((LovePlusTutorialPopupSession)Get("tutorialPopupSession")).Visible;
                first.ReportExternalFailure(new IOException("Injected external failure while tutorial is open."));
                Need(!panel.IsVisible && Get("tutorialPopupSession") == null && slot.Guide.HasSeenTutorial(268),
                    "A faulted VM left its tutorial covering the failure UI or erased Guide history.");

                var retired = Start(2);
                var active = Start(3);
                var activeOwner = Get("tutorialPopupSession");
                retired.ReportExternalFailure(new IOException("Retired VM callback."));
                Need(panel.IsVisible && ReferenceEquals(Get("tutorialPopupSession"), activeOwner) &&
                    active.Status == ScenarioRuntimeStatus.Suspended, "An old VM fault retired the new popup.");
                Need(!((LovePlusTutorialPopupSession)activeOwner).BeginClose(request, 1),
                    "An old page was accepted by the replacement host owner.");
                active.ReportExternalFailure(new IOException("Current VM callback."));
                Need(!panel.IsVisible && Get("tutorialPopupSession") == null && slot.Guide.HasSeenTutorial(270),
                    "The replacement VM did not retire its own popup on fault.");
                Debug.Log("LOVEPLUS_TUTORIAL_POPUP_HOST_FAULT_OK actual Bootstrap, scoped wait, persistent Guide, current/retired VM faults");
            }
            finally
            {
                Invoke("RetireTutorialPopup"); Set("tutorialPopupPanel", null);
                UnityEngine.Object.DestroyImmediate(holder);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void BeginCase()
        {
            guide = LovePlusGuideState.CreateNew(); current = true;
            var state = new ScenarioGameState(); state.WriteGlobal(0, 99);
            var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () => owner.PollBusy()
                ? new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation, 0, "tutorial-view") : null);
            driver = canvas.gameObject.AddComponent<ScenarioRuntimeDriver>();
            var completion = new Completion();
            driver.Initialize(state, commands, completionSource: completion);
            owner = new LovePlusTutorialPopupSession(guide, driver.Runtime, () => current,
                request => panel.Show(request, value => owner.BeginClose(request, value), () =>
                {
                    if (index == 8) throw new IOException("Injected closing callback failure.");
                    owner.FinishClose(request);
                },
                    error => driver.Runtime.ReportExternalFailure(error)));
            if (index == 7)
            {
                var texts = LovePlusFriendMailTextCatalog.LoadFromResources();
                panel.Initialize(canvas.transform, Resources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    value => texts.Resolve(0x1900, value), _ => throw new IOException("Injected sound callback failure."));
            }
            else if (index == 8)
            {
                var texts = LovePlusFriendMailTextCatalog.LoadFromResources();
                panel.Initialize(canvas.transform, Resources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    value => texts.Resolve(0x1900, value), sounds.Add);
            }
            completion.Owner = owner;
            owner.Configure(commands);
            driver.StartScenario(TutorialPopupSmokeTest.Program(Arguments()));
            Need(!panel.CanSelect, "An opening popup accepted input before its window completed.");
            canvas.GetComponentsInChildren<Button>().First().onClick.Invoke();
            Need(owner.PollBusy() && !owner.Visible.Closing && state.ReadGlobal(0) == 99,
                "Input during opening selected an answer.");
            stage = 1;
        }

        private static void Finish()
        {
            if (stopping) return;
            stopping = true; EditorApplication.update -= Tick;
            if (driver != null) driver.enabled = false;
            owner?.Dispose(); panel?.HideImmediately();
            File.WriteAllText(Path.Combine(output, "result.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                { passed = failure == null, checks, completedCases = index, failure = failure?.ToString(),
                    scope = "Actual type9 panel, native1021/native1 VM, generated pointer events, opening/closing input gate, original feedback selectors, sound/close callback faults; explicit Guide/new-slot fixture. No natural117/953 entry, original pixels, Android or physical input claim." }, Newtonsoft.Json.Formatting.Indented));
            EditorApplication.isPlaying = false;
        }

        private static void VerifyBodyFits()
        {
            var body = canvas.GetComponentsInChildren<Text>().Single(value => value.name == "Tutorial Body");
            var original = body.text;
            var texts = LovePlusFriendMailTextCatalog.LoadFromResources();
            var scroll = body.GetComponentInParent<ScrollRect>();
            foreach (var category in new[] { 32, 35 })
            for (var item = 1; item <= (category == 32 ? 5 : 10); item++)
            {
                body.text = texts.Resolve(0x1900, LovePlusLplusPresentation.GuideTextIndex(category, item));
                LayoutRebuilder.ForceRebuildLayoutImmediate(body.rectTransform);
                Canvas.ForceUpdateCanvases();
                Need(!body.resizeTextForBestFit && body.fontSize == 11 &&
                    body.rectTransform.rect.height + 1 >= body.preferredHeight,
                    "A formal tutorial translation was clipped or shrunk: " + category + "/" + item);
                scroll.verticalNormalizedPosition = 1;
                ExecuteEvents.Execute(scroll.gameObject, new PointerEventData(EventSystem.current)
                    { scrollDelta = new Vector2(0, -1000) }, ExecuteEvents.scrollHandler);
                Canvas.ForceUpdateCanvases();
                Need(body.rectTransform.rect.height <= scroll.viewport.rect.height + 1 ||
                    scroll.verticalNormalizedPosition < .01f, "Long tutorial text could not reach its end.");
            }
            body.text = original;
            LayoutRebuilder.ForceRebuildLayoutImmediate(body.rectTransform);
            Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1;
        }

        private static void Capture(string name, int width, int height)
        {
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; var oldPlane = canvas.planeDistance;
            var oldActive = RenderTexture.active;
            var target = new RenderTexture(width, height, 24);
            var cameraObject = new GameObject("Tutorial UI Capture", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                RenderTexture.active = oldActive; camera.targetTexture = null; target.Release();
                UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void Need(bool valid, string message, bool count = true)
        {
            if (!valid) throw new InvalidOperationException(message);
            if (count) checks++;
        }
    }
}
