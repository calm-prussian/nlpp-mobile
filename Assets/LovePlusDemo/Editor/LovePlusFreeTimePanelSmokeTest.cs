using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFreeTimePanelSmokeTest
    {
        private static EventSystem inputEvents;
        private static IEnumerator standaloneProof;
        private static double standaloneDeadline;
        private static int standaloneFrame;
        private static string standaloneFailure;

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Free-time input proof requires graphics.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            standaloneProof = null; standaloneFailure = null;
            standaloneDeadline = EditorApplication.timeSinceStartup + 60;
            standaloneFrame = -1;
            EditorApplication.playModeStateChanged += StandaloneState;
            EditorApplication.update += StandaloneTick;
            EditorApplication.isPlaying = true;
        }

        private static void StandaloneTick()
        {
            if (!Application.isPlaying || standaloneFrame == Time.frameCount) return;
            standaloneFrame = Time.frameCount;
            try
            {
                Require(EditorApplication.timeSinceStartup < standaloneDeadline, "Free-time input proof timed out.");
                if (standaloneProof == null) standaloneProof = RunInPlayMode();
                if (standaloneProof.MoveNext()) return;
            }
            catch (Exception error) { standaloneFailure = error.ToString(); Debug.LogError(error); }
            EditorApplication.update -= StandaloneTick;
            (standaloneProof as IDisposable)?.Dispose();
            EditorApplication.isPlaying = false;
        }

        private static void StandaloneState(PlayModeStateChange value)
        {
            if (value != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= StandaloneState;
            if (standaloneFailure == null) Debug.Log("LOVEPLUS_FREE_TIME_UI_OK");
            EditorApplication.Exit(standaloneFailure == null ? 0 : 1);
        }

        public static IEnumerator RunInPlayMode()
        {
            Require(Application.isPlaying, "Pointer proof requires a rendered PlayMode Canvas.");
            var canvasHost = new GameObject("Free-time panel proof", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var canvas = canvasHost.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32760;
            var events = EventSystem.current == null ? new GameObject("Free-time event proof", typeof(EventSystem)) : null;
            inputEvents = events != null ? events.GetComponent<EventSystem>() : EventSystem.current;
            var panel = new LovePlusLoverFreeTimePanel(canvasHost.transform, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), id => "Choice " + id);
            using var session = new LovePlusLoverFreeTimeSession(panel.Show, panel.Close);
            try
            {
                session.Start(LovePlusLoverFreeTimeRequest.ForDate(0, null, 0));
                yield return null;
                Require(!panel.Root.GetComponentsInChildren<Text>().Any(text => text.text == "轻触画面继续") &&
                    panel.Root.GetComponentsInChildren<Button>().Any(button => button.name == "Free Time Next"),
                    "An ordinary date without menu choices still shows the placeholder sheet instead of the original Next button.");
                var normal = session.CreateAllWaitTicket();
                Click(panel.Root.GetComponentsInChildren<Button>().Single(button => button.name == "Free Time Next"));
                Require(session.IsComplete(normal) && session.EndType == 0,
                    "The ordinary Next button did not release its actual normal0 wait.");
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.invite_to_eat_rest = 1; snapshot.extra_spots_remaining = 2;
                var request = LovePlusLoverFreeTimeRequest.ForDate(0, LovePlusLoverDateScriptState.Restore(snapshot), 0);
                session.Start(request);
                yield return null;
                var firstGeneration = session.Generation;
                var ticket = session.CreateAllWaitTicket();
                Require(ticket != null && !session.IsComplete(ticket), "A visible menu did not hold its real all-wait ticket.");
                var buttons = panel.Root.GetComponentsInChildren<Button>().Where(value => value.name.StartsWith("Free Time Menu ", StringComparison.Ordinal)).ToArray();
                Require(buttons.Select(value => value.name).OrderBy(value => value).SequenceEqual(new[] { "Free Time Menu 6", "Free Time Menu 9" }),
                    "Panel offered a disabled original action.");
                Click(buttons.Single(value => value.name == "Free Time Menu 6"));
                Require(panel.Root == null && session.IsComplete(ticket) && session.EndType == 1,
                    "A real menu click did not close the UI before releasing the ticket.");
                session.Start(request);
                yield return null;
                ticket = session.CreateAllWaitTicket();
                var arrowButton = panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == "Free Time Action");
                var arrowRect = (RectTransform)arrowButton.transform;
                var arrowPointer = Raycast(arrowButton, RectTransformUtility.WorldToScreenPoint(null, arrowRect.TransformPoint(arrowRect.rect.center)));
                ExecuteEvents.Execute(arrowButton.gameObject, arrowPointer, ExecuteEvents.pointerDownHandler);
                Require(!session.IsComplete(ticket), "Arrow press fabricated a completed special action.");
                ExecuteEvents.Execute(arrowButton.gameObject, arrowPointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(arrowButton.gameObject, arrowPointer, ExecuteEvents.pointerClickHandler);
                Require(session.IsComplete(ticket) && session.EndType == 4, "Separate arrow release did not return original special4.");
                session.Start(request);
                yield return null;
                ticket = session.CreateAllWaitTicket();
                Require(!panel.NotifyBackgroundFeedback(firstGeneration, true) && !session.IsComplete(ticket), "Stale background feedback closed another task.");
                var background = panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == "Free Time Next");
                var nextRect = (RectTransform)background.transform;
                var position = RectTransformUtility.WorldToScreenPoint(null, nextRect.TransformPoint(nextRect.rect.center));
                var pointer = Raycast(background, position);
                ExecuteEvents.Execute(background.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                Require(panel.Root != null && !session.IsComplete(ticket), "Background pointer-down closed the task before release.");
                ExecuteEvents.Execute(background.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(background.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Require(panel.Root == null && session.IsComplete(ticket) && session.EndType == 0,
                    "Actual background pointer release did not acknowledge the visible task.");
                snapshot.invite_to_eat_rest = 0; snapshot.extra_spots_remaining = 0;
                session.Start(LovePlusLoverFreeTimeRequest.ForDate(0, LovePlusLoverDateScriptState.Restore(snapshot), 0));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                var emptyButtons = panel.Root.GetComponentsInChildren<Button>();
                Require(emptyButtons.Select(value => value.name).OrderBy(value => value).SequenceEqual(new[] { "Free Time Action", "Free Time Next" }),
                    "Empty menu must preserve the separately permitted camera and normal Next actions only.");
                var cameraArt = (Image)emptyButtons.Single(value => value.name == "Free Time Action").targetGraphic;
                Require(cameraArt.sprite != null && !panel.Root.GetComponentsInChildren<Text>().Any(t => t.text == "▶"),
                    "The actual special action did not use the common HD camera entrance.");
                var onlyButton = emptyButtons.Single(value => value.name == "Free Time Next");
                var emptyPointer = Raycast(onlyButton, position);
                ExecuteEvents.Execute(onlyButton.gameObject, emptyPointer, ExecuteEvents.pointerDownHandler);
                Require(!session.IsComplete(ticket), "Empty menu completed before pointer release.");
                ExecuteEvents.Execute(onlyButton.gameObject, emptyPointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(onlyButton.gameObject, emptyPointer, ExecuteEvents.pointerClickHandler);
                Require(session.IsComplete(ticket) && session.EndType == 0, "An empty menu trapped the user despite enabled background feedback.");
                var inventory = LovePlusLoverItemInventory.CreateNew();
                session.Start(LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, new LovePlusLoverDateScriptState(), inventory));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                var homeMenus = panel.Root.GetComponentsInChildren<Button>().Where(value => value.name.StartsWith("Free Time Menu ", StringComparison.Ordinal)).ToArray();
                Require(homeMenus.Length == 3 && homeMenus.Count(value => value.IsInteractable()) == 1,
                    "A new actual category1 collection must show CD/DVD disabled and the game row available.");
                var game = homeMenus.Single(value => value.name == "Free Time Menu 5");
                Require(game.GetComponentInChildren<Text>().text == "一起玩游戏", "Original menu5/11 must be labelled as game.");
                Click(game);
                Require(session.IsComplete(ticket) && session.EndType == 11, "Actual home game row did not return native11.");
                inventory.mediaOwned[0] = true;
                session.Start(LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, new LovePlusLoverDateScriptState(), inventory));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                var music = panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == "Free Time Menu 7");
                Require(music.GetComponentInChildren<Text>().text == "一起听音乐", "Original menu7/15 must be labelled as music.");
                Click(music);
                Require(session.IsComplete(ticket) && session.EndType == 15, "Actual owned CD menu did not return native15.");
                var exhausted = new LovePlusLoverDateScriptState(); exhausted.SetFlag(2, true); exhausted.SetFlag(4, true);
                session.Start(LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, exhausted, inventory));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                Require(panel.Root.GetComponentsInChildren<Button>().Where(value => value.name.StartsWith("Free Time Menu ", StringComparison.Ordinal))
                    .All(value => !value.IsInteractable()), "Used home activities remained available.");
                var homeBackground = panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == "Free Time Next");
                var homeRect = (RectTransform)homeBackground.transform;
                var homePointer = Raycast(homeBackground,
                    RectTransformUtility.WorldToScreenPoint(null, homeRect.TransformPoint(homeRect.rect.center)));
                ExecuteEvents.Execute(homeBackground.gameObject, homePointer, ExecuteEvents.pointerDownHandler);
                Require(!session.IsComplete(ticket), "Mode7 completed before actual release.");
                ExecuteEvents.Execute(homeBackground.gameObject, homePointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(homeBackground.gameObject, homePointer, ExecuteEvents.pointerClickHandler);
                Require(session.IsComplete(ticket) && session.EndType == 0, "Mode7 normal feedback was replaced with a fabricated activity result.");
                var special = new LovePlusLoverDateScriptState(); special.SetActionPlan(0x3f000);
                for (var menu = 12; menu <= 17; menu++)
                {
                    session.Start(LovePlusLoverFreeTimeRequest.ForSpecialDate(0, special, 3, true));
                    yield return null;
                    ticket = session.CreateAllWaitTicket();
                    var specialMenus = panel.Root.GetComponentsInChildren<Button>()
                        .Where(value => value.name.StartsWith("Free Time Menu ", StringComparison.Ordinal)).ToArray();
                    Require(specialMenus.Length == 6, "Mode3 must display its six qualified topics.");
                    Click(specialMenus.Single(value => value.name == "Free Time Menu " + menu));
                    Require(session.IsComplete(ticket) && session.EndType == menu + 10,
                        "Special date topic click did not produce the original return value.");
                }
                session.Start(LovePlusLoverFreeTimeRequest.ForSpecialDate(0, special, 3, true));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                Click(panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == "Free Time Action"));
                Require(session.IsComplete(ticket) && session.EndType == 4, "Mode3 separate arrow lost the native return4.");
                snapshot.flags[20] = 1;
                session.Start(LovePlusLoverFreeTimeRequest.ForDate(0, LovePlusLoverDateScriptState.Restore(snapshot), 0));
                yield return null;
                ticket = session.CreateAllWaitTicket();
                Require(panel.Root.GetComponentsInChildren<Button>().Any(value => value.name == "Free Time Next"),
                    "Disabling special feedback must preserve original normal feedback13.");
                Require(!panel.Root.GetComponentsInChildren<Button>().Any(value => value.name == "Free Time Action"),
                    "Disabled special owner still displayed a clickable arrow.");
                Require(!panel.NotifyBackgroundFeedback(session.Generation, true) && !session.IsComplete(ticket),
                    "Disabled background interaction fabricated a special action.");
                panel.Dispose();
                Require(!session.IsActive && !session.IsComplete(ticket), "Cancelling the panel manufactured a completed result.");
                Debug.Log("LOVEPLUS_FREE_TIME_PANEL_OK: enabled menus only, EventSystem raycast click, actual close ticket, explicit background callback, stale/disabled/cancel boundaries");
            }
            finally
            {
                panel.Dispose(); UnityEngine.Object.DestroyImmediate(canvasHost);
                if (events != null) UnityEngine.Object.DestroyImmediate(events);
                inputEvents = null;
            }
        }

        private static void Click(Button button)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)button.transform.parent);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var pointer = Raycast(button, RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)));
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }
        private static PointerEventData Raycast(Button button, Vector2 position)
        {
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(inputEvents) { position = position, button = PointerEventData.InputButton.Left };
            // The caller yields a rendered frame after every new panel; native
            // Graphic depth and actual raycast priority must be available.
            var hits = new List<RaycastResult>(); button.GetComponentInParent<GraphicRaycaster>().Raycast(pointer, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button, "Rendered input surface is not pointer-reachable: " + button.name + " position=" + position +
                " rect=" + ((RectTransform)button.transform).rect + " screen=" + Screen.width + "x" + Screen.height +
                " depth=" + button.targetGraphic.depth + " hits=" + string.Join(",", hits.Select(hit => hit.gameObject.name)));
            pointer.pointerCurrentRaycast = hits[0]; return pointer;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
