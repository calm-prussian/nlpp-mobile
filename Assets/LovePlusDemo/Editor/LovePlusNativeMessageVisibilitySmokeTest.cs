using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    //Real native dispatch, presenter typing/callbacks, collapse control and uGUI
    //raycasting. Only the dialogue-producing VM command is a controlled seam.
    public static class LovePlusNativeMessageVisibilitySmokeTest
    {
        private static bool previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static string failure;
        private static double deadline;
        private static GameObject fixture, hud, window, speakerLayer, collapsed, options;
        private static Button advance, navigation, restore;
        private static Text body, speaker;
        private static CanvasGroup fade;
        private static GraphicRaycaster raycaster;
        private static UnityScenarioPresentationSink sink;
        private static LovePlusDialoguePresenter presenter;
        private static LovePlusDialogueWindowCollapseController collapse;
        private static ScenarioRuntime runtime, retired;
        private static NativeCommandRegistry commands;
        private static ScenarioGameState state;
        private static AudioSource voice;
        private static AudioClip clip;
        private static Font font;
        private static int phase, lines, restoredFrame;
        private static string before;

        public static void RunFromCommandLine()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            stopping = false; failure = null; phase = lines = 0;
            EditorApplication.playModeStateChanged += PlayState;
            EditorApplication.isPlaying = true;
        }

        private static void PlayState(PlayModeStateChange mode)
        {
            if (mode == PlayModeStateChange.EnteredPlayMode)
            {
                try { CreateFixture(); }
                catch (Exception error) { Finish(error); return; }
                deadline = EditorApplication.timeSinceStartup + 45;
                EditorApplication.update += Inspect;
            }
            if (mode != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= PlayState;
            EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
            EditorSettings.enterPlayModeOptions = previousOptions;
            if (failure != null) Debug.LogError("LOVEPLUS_NATIVE_MESSAGE_VISIBILITY_FAILED " + failure);
            else Debug.Log("LOVEPLUS_NATIVE_MESSAGE_VISIBILITY_PASS native0/1/256; three message roots; independent choice/HUD; actual raycasts; typing/tickets; collapsed state; stale VM; fault; forced AUTO; independent fade/voice/save state");
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void CreateFixture()
        {
            fixture = new GameObject("Native message visibility fixture");
            fixture.AddComponent<EventSystem>();
            var canvas = Child("Canvas", fixture.transform); canvas.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            raycaster = canvas.AddComponent<GraphicRaycaster>();
            hud = Child("Dialogue UI", canvas.transform);
            var rect = (RectTransform)hud.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.sizeDelta = Vector2.zero;
            window = Child("Original Dialogue Window", hud.transform);
            ((RectTransform)window.transform).anchoredPosition = new Vector2(0, -100);
            fade = window.AddComponent<CanvasGroup>(); fade.alpha = .75f;
            advance = ButtonAt("Advance Dialogue", window.transform, Vector2.zero);
            body = Label("Line", window.transform);
            speakerLayer = Child("Dialogue Speaker Layer", hud.transform); speaker = Label("Speaker", speakerLayer.transform);
            collapsed = Child("Collapsed Dialogue Bar", hud.transform);
            restore = ButtonAt("Restore", collapsed.transform, Vector2.zero);
            options = Child("Dialogue Options", hud.transform);
            navigation = ButtonAt("Independent HUD button", hud.transform, new Vector2(0, 200));
            var collapseButton = ButtonAt("Collapse", window.transform, new Vector2(100, 0));
            collapse = fixture.AddComponent<LovePlusDialogueWindowCollapseController>();
            collapse.Initialize(window, collapsed, speakerLayer, collapseButton, restore);
            voice = fixture.AddComponent<AudioSource>(); voice.playOnAwake = false;
            clip = AudioClip.Create("Retained silent voice fixture", 44100, 1, 44100, false); voice.clip = clip; voice.loop = true;
            presenter = fixture.AddComponent<LovePlusDialoguePresenter>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            presenter.Initialize(null, hud, speaker, body, (RectTransform)options.transform, advance, voice, font,
                windowCollapseController: collapse);
            presenter.SetTypewriterSpeed(120);
            Field("autoAdvanceDelaySeconds").SetValue(presenter, .01f);
            sink = fixture.AddComponent<UnityScenarioPresentationSink>(); sink.Initialize(voice, hud, speaker, body, (RectTransform)options.transform);
            sink.ConfigureMessageVisibilityRoots(window, speakerLayer, collapsed);
            sink.DialogueRequested += line =>
            {
                var vm = runtime; var ticket = vm.PendingTicket;
                //The producer publishes its own ticket before presenting.
                presenter.ShowScenarioLine(line, () => vm.Resume(ticket));
            };
            commands = LovePlusNativeCommands.CreateDefault(sink);
            state = new ScenarioGameState(); before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            commands.Register(65000, context =>
            {
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue, label: "message fixture");
                var line = new SceneDialogueLine();
                typeof(SceneDialogueLine).GetProperty("Text").SetValue(line, "line " + ++lines);
                //Publish the controlled dialogue after ScenarioRuntime has
                //installed the ticket, exactly as its production driver does.
                pendingLine = line; pendingTicket = ticket;
                return ScenarioCommandResult.Suspended(ticket);
            });
            commands.Register(65001, _ => { presenter.SetForceAutoMessage(false); return ScenarioCommandResult.Completed(); });
            commands.Register(65002, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform)));
            runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1075, 0), Call(65000), Call(65000),
                Call(1075, 256), Call(65000))) == ScenarioRuntimeStatus.Suspended, "Native hide did not reach dialogue.");
            PresentPending();
        }

        private static SceneDialogueLine pendingLine;
        private static ScenarioAsyncTicket pendingTicket;
        private static void PresentPending()
        {
            if (pendingLine == null) return;
            Need(ReferenceEquals(runtime.PendingTicket, pendingTicket), "The native command replaced its dialogue ticket.");
            var line = pendingLine; pendingLine = null; sink.ShowDialogue(line);
        }

        private static void Inspect()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Visibility play test timed out at phase " + phase);
                PresentPending();
                if (Field("scenarioLineCoroutine").GetValue(presenter) != null) return;
                if (phase == 0)
                {
                    Hidden(); Need(body.text == "line 1", "Hidden text stopped typing.");
                    var ticket = runtime.PendingTicket; advance.onClick.Invoke();
                    Need(ReferenceEquals(ticket, runtime.PendingTicket), "A hidden message accepted a queued click.");
                    Need(!presenter.ForceAutoMessage && !presenter.AutoModeEnabled, "Visibility changed AUTO.");
                    collapse.SetCollapsed(true); runtime.Resume(ticket); PresentPending(); phase++;
                }
                else if (phase == 1)
                {
                    Hidden(); Need(body.text == "line 2" && collapse.IsCollapsed, "A new hidden line reset the collapse preference.");
                    runtime.Resume(runtime.PendingTicket); PresentPending(); phase++;
                }
                else if (phase == 2)
                {
                    Need(collapse.IsCollapsed && Alpha(collapsed) == 1 && Alpha(speakerLayer) == 1,
                        "Native show did not restore the collapsed message surfaces.");
                    restore.onClick.Invoke(); Need(!collapse.IsCollapsed && Mathf.Approximately(Alpha(window), .75f), "Native show lost the independent window fade.");
                    restoredFrame = Time.frameCount; phase++;
                }
                else if (phase == 3)
                {
                    //A restored inactive uGUI branch rebuilds its Graphic
                    //raycast geometry on the following player frame.
                    if (Time.frameCount <= restoredFrame + 1) return;
                    Need(Hits(advance) && Hits(navigation), $"Shown message/HUD cannot receive pointer input: advance={Hits(advance)}, HUD={Hits(navigation)}, active={advance.gameObject.activeInHierarchy}, interactable={advance.IsInteractable()}, cull={advance.GetComponent<Image>().canvasRenderer.cull}.");
                    advance.onClick.Invoke(); Need(runtime.Status == ScenarioRuntimeStatus.Completed, "Shown message did not advance its own ticket.");
                    retired = runtime; runtime = new ScenarioRuntime(state, commands);
                    runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1075, 0), Call(65000))); PresentPending();
                    sink.ReleaseNativeMessageVisibility(retired); Hidden();
                    runtime.ReportExternalFailure(new OperationCanceledException("Visibility fixture exit"));
                    Need(Alpha(speakerLayer) == 1, "Fault left the reused text box hidden.");
                    presenter.SetForceAutoMessage(true);
                    runtime = new ScenarioRuntime(state, commands);
                    runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1075, 0), Call(65000), Call(65001), Call(1075, 1), Call(65000)));
                    PresentPending(); Hidden(); phase++;
                }
                else if (phase == 4 && lines == 6)
                {
                    Need(runtime.Status == ScenarioRuntimeStatus.Suspended && body.text == "line 6" && Alpha(speakerLayer) == 1,
                        "Forced AUTO could not continue through a hidden line and restore the next one.");
                    Need(!presenter.ForceAutoMessage && voice.clip == clip && voice.loop, "Visibility changed voice or AUTO state.");
                    Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Message visibility changed saved state or RNG.");
                    advance.onClick.Invoke(); Need(runtime.Status == ScenarioRuntimeStatus.Completed, "Final visible ticket did not complete.");
                    runtime = new ScenarioRuntime(state, commands);
                    Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1075, 0), Call(65002), Call(1075, 1))) ==
                        ScenarioRuntimeStatus.Suspended, "Native hide did not reach the scripted choice fixture.");
                    var choiceTicket = runtime.PendingTicket;
                    presenter.ShowTextChoices(new[] { "Yes", "No" }, choice =>
                    {
                        Need(choice == 0 && ReferenceEquals(runtime.PendingTicket, choiceTicket),
                            "Independent choice did not retain the original VM ticket.");
                        runtime.Resume(choiceTicket);
                    });
                    restoredFrame = Time.frameCount; phase++;
                }
                else if (phase == 5 && Time.frameCount > restoredFrame + 1)
                {
                    var choice = options.GetComponentsInChildren<Button>().First(button => button.name == "Scenario Choice 1");
                    Hidden();
                    Need(Alpha(options) == 1 && choice.IsInteractable() && Hits(choice),
                        "Native0 hid or blocked an independent scripted choice.");
                    choice.onClick.Invoke();
                    Need(runtime.Status == ScenarioRuntimeStatus.Completed, "Independent choice did not resume the script.");
                    Finish(null);
                }
            }
            catch (Exception error) { Finish(error); }
        }

        private static void Hidden()
        {
            Need(Alpha(window) == 0 && Alpha(speakerLayer) == 0 && Alpha(collapsed) == 0,
                $"Native0 left part of the message visible: phase={phase}, lines={lines}, window={Alpha(window)}, speaker={Alpha(speakerLayer)}, collapsed={Alpha(collapsed)}, options={Alpha(options)}, runtime={runtime.Status}.");
            Need(hud.activeInHierarchy && hud.GetComponent<CanvasGroup>() == null && navigation.IsInteractable() && Hits(navigation),
                "Native0 hid or blocked the independent HUD.");
            Need(!Hits(advance), "Hidden text box still receives pointer hits.");
            Need(runtime.RegisteredAsyncCommands.Count == 0, "Native1075 registered an asynchronous wait.");
        }
        private static bool Hits(Button button)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
                { position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)) };
            var hits = new List<RaycastResult>(); raycaster.Raycast(pointer, hits);
            return hits.Any(hit => hit.gameObject.GetComponentInParent<Button>() == button);
        }
        private static float Alpha(GameObject root) => root.GetComponents<CanvasGroup>().Aggregate(1f, (a, group) => a * group.alpha);
        private static GameObject Child(string name, Transform parent)
        { var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false); return go; }
        private static Button ButtonAt(string name, Transform parent, Vector2 position)
        { var go = Child(name, parent); var rect = (RectTransform)go.transform; rect.sizeDelta = new Vector2(80, 30); rect.anchoredPosition = position; go.AddComponent<Image>(); return go.AddComponent<Button>(); }
        private static Text Label(string name, Transform parent)
        { var go = Child(name, parent); var text = go.AddComponent<Text>(); text.raycastTarget = false; return text; }
        private static FieldInfo Field(string name) => typeof(LovePlusDialoguePresenter).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish(Exception error)
        {
            if (stopping) return; stopping = true; failure = error?.ToString(); EditorApplication.update -= Inspect;
            if (fixture != null) UnityEngine.Object.Destroy(fixture);
            if (clip != null) UnityEngine.Object.Destroy(clip);
            EditorApplication.isPlaying = false;
        }
    }
}
