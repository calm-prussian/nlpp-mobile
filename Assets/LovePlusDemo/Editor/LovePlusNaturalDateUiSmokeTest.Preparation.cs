using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // A focused branch of the real Home -> p900 harness. This driver never
    // creates a selection owner, executes a native, or fabricates the gift UI.
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static bool preparationUiOnly;
        private static int preparationProofStep;
        private static LovePlusLoverDateSession preparationProofSession;
        private static ScenarioRuntime preparationProofRuntime;
        private static ScenarioAsyncTicket preparationProofTicket;
        private static string preparationProofBefore, preparationDefaultPreview;
        private static uint[] preparationProofRandom;
        private static int[] preparationProofAvailable;
        private static readonly int[] PreparationProofTarget = { 4, 6, 2, 3 };
        private static readonly List<object> preparationProofObservations = new List<object>();
        private static int preparationProofClicks, preparationProofScrolls, preparationProofCaptures;
        private static bool preparationProofShortScrolled, preparationProofConfirmed;
        private static readonly List<int> abilityTutorialPages = new List<int>();

        private static void ResetPreparationUiProof()
        {
            preparationUiOnly = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_PREPARATION_ONLY") == "1";
            preparationProofStep = preparationProofClicks = preparationProofScrolls = preparationProofCaptures = 0;
            preparationProofSession = null; preparationProofRuntime = null; preparationProofTicket = null;
            preparationProofBefore = preparationDefaultPreview = null;
            preparationProofRandom = null; preparationProofAvailable = null;
            preparationProofShortScrolled = preparationProofConfirmed = false;
            preparationProofObservations.Clear();
            abilityTutorialPages.Clear();
        }

        private static bool DriveFirstAbilityTutorial(LovePlusPersistentSession slot, LovePlusLoverDateSession session)
        {
            var panel = Get<LovePlusLoverDateSelectionPanel>("loverDateSelection")?.Root;
            var modal = panel == null ? null : panel.transform.Find("Date Ability Tutorial");
            if (modal == null || !modal.gameObject.activeInHierarchy) return false;
            if (Get<UnityScenarioScreenSink>("screenPresentation").IsFading ||
                Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsBackgroundFading ||
                Get<LovePlusStartupSequenceController>("startupSequence").IsLoading) return true;
            var dialog = modal.GetComponentsInChildren<LovePlusInformationDialog>().Single();
            var page = int.Parse(dialog.name.Substring("Tutorial Page ".Length));
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            var ticket = runtime.PendingTicket;
            Require(ticket != null && runtime.RegisteredAsyncCommands.Contains(135u) &&
                !session.Preparation.AbilitySelectionReady && !session.Preparation.AbilitySelected &&
                slot.Guide.HasSeenTutorial(111 + page), "Ability tutorial escaped its 135 wait or failed to mark its visible page.");
            Require(dialog.ConfirmButton.Label.text == (page == 1 ? "是" : page == 5 ? "O K" : "下一步") &&
                dialog.CancelButton.gameObject.activeInHierarchy == (page == 1), "Wrong first-ability tutorial buttons.");
            if (preparationUiOnly) Capture("ability-tutorial-" + page);
            if (ClickVisibleChoice(dialog.ConfirmButton))
            {
                abilityTutorialPages.Add(page);
                Require(ReferenceEquals(runtime.PendingTicket, ticket) && !session.Preparation.AbilitySelectionReady,
                    "A tutorial answer released 135 or submitted an allocation.");
            }
            return true;
        }

        // Return false while the actual p900/dialogue/native1 path needs the
        // ordinary harness. Once135 is visible, keep its actual ticket pending
        // until all read-only UI interactions and the real confirm are checked.
        private static bool DrivePreparationUiProof()
        {
            var session = Get<LovePlusLoverDateSession>("loverDateSession");
            if (session == null) return false;
            var menu = Get<LovePlusLoverDateSelectionPanel>("loverDateSelection")?.Root;
            var view = menu == null ? null : menu.GetComponentInChildren<LovePlusDatePreparationView>();
            if (preparationProofStep == 5)
            {
                Require(ReferenceEquals(session, preparationProofSession), "Preparation proof changed its real DateSession before gift selection.");
                var gift = menu == null ? null : menu.GetComponentsInChildren<Transform>()
                    .FirstOrDefault(value => value.name == "Calling Date Gift" && value.gameObject.activeInHierarchy);
                if (gift == null) return false;
                VerifyPreparationGift(session, gift.gameObject);
                return true;
            }
            if (view == null || !view.gameObject.activeInHierarchy) return false;
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            if (preparationProofStep == 0)
            {
                //135 is created in parallel with p900's opening white fade.
                // Observe its real completion before judging the retained room
                // background; do not change presentation state for a capture.
                if (Get<UnityScenarioScreenSink>("screenPresentation").IsFading ||
                    Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsBackgroundFading ||
                    Get<LovePlusStartupSequenceController>("startupSequence").IsLoading) return true;
                Require(abilityTutorialPages.SequenceEqual(new[] { 1, 2, 3, 4, 5 }),
                    "The fresh date fixture did not receive every first-ability tutorial page in order.");
                Require(session.Preparation.AbilitySelectionActive && !session.Preparation.AbilitySelected &&
                    !session.Preparation.AbilitySelectionReady, "Visible135 UI did not own its uncommitted ability child.");
                Require(runtime.PendingTicket != null && runtime.RegisteredAsyncCommands.Contains(135u) &&
                    Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, runtime.PendingTicket),
                    "Preparation UI is not suspended on the actual registered135 wait.");
                preparationProofSession = session; preparationProofRuntime = runtime; preparationProofTicket = runtime.PendingTicket;
                preparationProofBefore = PreparationStateSnapshot(session);
                preparationProofRandom = session.State.CaptureRandomState();
                preparationProofAvailable = session.Preparation.AbilitySelectionAvailableGrades.ToArray();
                Require(preparationProofAvailable.Zip(PreparationProofTarget, (capacity, grade) => capacity >= grade).All(value => value),
                    "The preparation UI fixture must provide actual available grades for [4,6,2,3].");
                Require(view.Selected.All(value => value == 0), "The real135 child did not begin with four zero grades.");
                preparationDefaultPreview = JsonConvert.SerializeObject(view.Preview);
                WritePreparationPresentation();
                LovePlusDatePreparationHeartComparison.Capture(Get<Font>("uiFont"), output);
                CapturePreparationViews("preparation-default", view, false);
                preparationProofStep = 1;
                return true;
            }
            VerifyPreparationUncommitted(view);
            if (preparationProofStep == 1)
            {
                if (!ClickPreparation(view, "Ability Details")) return true;
                Require(view.HelpVisible, "The actual Details button did not open its child overlay.");
                CapturePreparationViews("preparation-details-first", view, true);
                preparationProofStep = 2;
                return true;
            }
            if (preparationProofStep == 2)
            {
                CapturePreparationViews("preparation-details-last", view, true, () =>
                {
                    var scroll = PreparationHelpScroll(view);
                    ScrollPreparation(scroll, -100);
                    Require(PreparationVerticallyVisible(PreparationFind(view, "Ability Help Entry 17") as RectTransform, scroll.viewport),
                        "Actual help scrolling did not expose the final native explanation.");
                });
                Require(ClickPreparation(view, "Ability Details"), "The visible Details toggle is not pointer reachable.");
                Require(!view.HelpVisible, "Clicking Details again did not close its own popup.");
                VerifyPreparationUncommitted(view);
                Require(ClickPreparation(view, "Ability Details"), "The Details button is not pointer reachable after closing.");
                Require(view.HelpVisible, "Details could not reopen its retained selection child.");
                // This harness keeps its portrait camera disabled. Render the
                //new popup before pointer input, as the player's next visible
                //frame would; unrendered Graphic.depth==-1 is not raycastable.
                CapturePreparationViews("preparation-details-reopened", view, true);
                var outside = PreparationFind(view, "Ability Help Outside").GetComponent<Button>();
                Require(ClickPreparationOutside(outside), "The real help backdrop is not pointer reachable outside its window.");
                preparationProofClicks++;
                Require(!view.HelpVisible, "The real outside pointer click did not close help.");
                VerifyPreparationUncommitted(view);
                Require(JsonConvert.SerializeObject(view.Preview) == preparationDefaultPreview,
                    "Opening, scrolling or closing Details changed the preview selection.");
                preparationProofStep = 3;
                return true;
            }
            if (preparationProofStep == 3)
            {
                // Input is sent inside the short-resolution capture, after the
                // actual canvas has resized. No normalizedPosition assignment.
                LovePlusScenarioCapture.Capture(demo, output, "preparation-short-screen-input", 720, 1280, verify: () =>
                {
                    var scroll = PreparationMainScroll(view);
                    var before = scroll.content.anchoredPosition.y;
                    ScrollPreparation(scroll, -100);
                    preparationProofShortScrolled = scroll.content.anchoredPosition.y > before + .1f;
                    Require(scroll.content.rect.height <= scroll.viewport.rect.height + .1f || preparationProofShortScrolled,
                        "Short-screen overflow did not respond to an actual EventSystem scroll.");
                    for (var axis = 0; axis < 4; axis++)
                    {
                        var target = "Ability Heart " + axis + " " + PreparationProofTarget[axis];
                        Require(ClickPreparation(view, target), "The scrolled allocation heart is not pointer reachable: " + target);
                        Require(view.Selected[axis] == PreparationProofTarget[axis], "A physical heart click produced the wrong native grade.");
                        VerifyPreparationUncommitted(view);
                    }
                    Require(view.Selected.SequenceEqual(PreparationProofTarget), "Actual heart inputs did not produce [4,6,2,3].");
                    VerifyPreparationVisuals(view, false);
                    preparationProofObservations.Add(new { state = "short-screen-input", width = 720, height = 1280,
                        viewport = scroll.viewport.rect.height, content = scroll.content.rect.height,
                        scrolled = preparationProofShortScrolled, selected = view.Selected.ToArray() });
                });
                preparationProofCaptures++;
                Require(JsonConvert.SerializeObject(view.Preview) != preparationDefaultPreview,
                    "Selecting hearts did not update the actual preview projection.");
                CapturePreparationViews("preparation-selected-plan", view, false,
                    () => ScrollPreparation(PreparationMainScroll(view), 100));
                CapturePreparationViews("preparation-selected-ability", view, false,
                    () => ScrollPreparation(PreparationMainScroll(view), -100));
                preparationProofStep = 4;
                return true;
            }
            if (preparationProofStep == 4)
            {
                Require(view.Selected.SequenceEqual(PreparationProofTarget), "Confirmation lost the visible selection.");
                var before = PreparationStateSnapshot(session);
                if (!ClickPreparation(view, "Ability Confirm")) return true;
                Require(session.Preparation.AbilitySelectionReady && !session.Preparation.AbilitySelected &&
                    ReferenceEquals(runtime.PendingTicket, preparationProofTicket) && PreparationStateSnapshot(session) == before &&
                    session.State.CaptureRandomState().SequenceEqual(preparationProofRandom),
                    "The actual confirmation published player state before the original135/native1 poll.");
                preparationProofConfirmed = true; preparationProofStep = 5;
                WritePreparationProof(false);
                return true;
            }
            throw new InvalidOperationException("Unexpected preparation proof step: " + preparationProofStep);
        }

        private static void VerifyPreparationUncommitted(LovePlusDatePreparationView view)
        {
            var session = Get<LovePlusLoverDateSession>("loverDateSession");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            Require(ReferenceEquals(session, preparationProofSession) && ReferenceEquals(runtime, preparationProofRuntime) &&
                ReferenceEquals(runtime.PendingTicket, preparationProofTicket) && runtime.RegisteredAsyncCommands.Contains(135u),
                "A read-only preparation interaction replaced or released its actual135 owner.");
            Require(session.Preparation.AbilitySelectionActive && !session.Preparation.AbilitySelectionReady &&
                !session.Preparation.AbilitySelected && PreparationStateSnapshot(session) == preparationProofBefore &&
                session.State.CaptureRandomState().SequenceEqual(preparationProofRandom),
                "Preparation preview/help changed Player, Date, published Power or RNG.");
            Require(session.Preparation.AbilitySelectionAvailableGrades.SequenceEqual(preparationProofAvailable),
                "Preparation input changed the task's frozen capacity.");
            var projected = session.Preparation.CaptureAbilityPreview(view.Selected.ToArray());
            Require(JsonConvert.SerializeObject(projected) == JsonConvert.SerializeObject(view.Preview) &&
                PreparationStateSnapshot(session) == preparationProofBefore,
                "The visible preview differs from the actual pure native-rule projection.");
        }

        private static string PreparationStateSnapshot(LovePlusLoverDateSession session) => JsonConvert.SerializeObject(new
        {
            player = session.State.CaptureSnapshot(), lover = session.Progression.LoverMode.CaptureSnapshot(),
            date = session.Date.CaptureSnapshot(), publishedPower = session.Preparation.Power,
            session.Preparation.AbilitySelected
        });

        private static Transform PreparationFind(LovePlusDatePreparationView view, string name)
        {
            // Unity destroys a closed help overlay at the end of the frame.
            // Its inactive children are not the reopened interactive owner.
            var matches = view.GetComponentsInChildren<Transform>(true).Where(value => value.name == name).ToArray();
            var active = matches.Where(value => value.gameObject.activeInHierarchy).ToArray();
            return active.Length == 1 ? active[0] : matches.Single();
        }

        private static ScrollRect PreparationMainScroll(LovePlusDatePreparationView view) =>
            PreparationFind(view, "Preparation Viewport").GetComponent<ScrollRect>();

        private static ScrollRect PreparationHelpScroll(LovePlusDatePreparationView view) =>
            PreparationFind(view, "Ability Help Window").GetComponentInChildren<ScrollRect>();

        private static bool ClickPreparation(LovePlusDatePreparationView view, string name)
        {
            var button = PreparationFind(view, name).GetComponent<Button>();
            if (!ClickAt(button, new Vector2(.5f, .5f))) return false;
            preparationProofClicks++; return true;
        }

        private static bool ClickPreparationOutside(Button outside)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)outside.transform;
            var canvas = outside.GetComponentInParent<Canvas>().rootCanvas;
            var point = rect.TransformPoint(new Vector2(rect.rect.center.x, Mathf.Lerp(rect.rect.yMin, rect.rect.yMax, .08f)));
            var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, point) };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            File.WriteAllText(Path.Combine(output, "preparation-outside-hits.json"), JsonConvert.SerializeObject(new {
                screen = new[] { Screen.width, Screen.height }, point = new[] { pointer.position.x, pointer.position.y },
                rect = rect.rect.ToString(), canvas = canvas.renderMode.ToString(), hits = hits.Select(hit => new {
                    hit.gameObject.name, button = hit.gameObject.GetComponentInParent<Button>()?.name,
                    depth = hit.depth, order = hit.sortingOrder })
            }, Formatting.Indented));
            return ClickAt(outside, new Vector2(.5f, .08f));
        }

        private static void WritePreparationPresentation()
        {
            var canvas = Get<Canvas>("canvas");
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var screen = Get<UnityScenarioScreenSink>("screenPresentation");
            File.WriteAllText(Path.Combine(output, "preparation-presentation.json"), JsonConvert.SerializeObject(new {
                background = background.Current, screen.IsFading, screen.OverlayAlpha, screen.LastFadeMode,
                backdrop = Get<GameObject>("fullBleedBackdrop").activeInHierarchy,
                graphics = canvas.GetComponentsInChildren<Graphic>().Select(graphic => new {
                    graphic.name, parent = graphic.transform.parent.name, type = graphic.GetType().Name,
                    color = graphic.color.ToString(), size = graphic.rectTransform.rect.ToString(),
                    texture = graphic.mainTexture == null ? null : graphic.mainTexture.name,
                    graphic.raycastTarget, layer = graphic.gameObject.layer,
                    canvas = graphic.canvas?.name, sorting = graphic.canvas?.sortingOrder })
            }, Formatting.Indented));
        }

        private static void ScrollPreparation(ScrollRect scroll, float delta)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = scroll.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, scroll.viewport.TransformPoint(scroll.viewport.rect.center)),
                scrollDelta = new Vector2(0, delta), button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count != 0 && hits[0].gameObject.GetComponentInParent<ScrollRect>() == scroll,
                "The real EventSystem scroll hit another owner instead of the preparation viewport.");
            pointer.pointerCurrentRaycast = hits[0];
            Require(ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.scrollHandler) != null,
                "The actual viewport did not consume its scroll event.");
            Canvas.ForceUpdateCanvases(); preparationProofScrolls++;
        }

        private static void CapturePreparationViews(string name, LovePlusDatePreparationView view, bool help, Action input = null)
        {
            foreach (var height in new[] { 1280, 1592 })
            {
                LovePlusScenarioCapture.Capture(demo, output, name + "-" + height, 720, height, verify: () =>
                {
                    input?.Invoke(); VerifyPreparationVisuals(view, help); VerifyPreparationUncommitted(view);
                    preparationProofObservations.Add(new { state = name, width = 720, height,
                        selected = view.Selected.ToArray(), effects = view.Preview.PlanSlots.Select(value => value.EffectId).ToArray(),
                        icons = view.Preview.PlanSlots.Select(value => value.IconIndex).ToArray(),
                        rewards = view.Preview.Rewards.Select(value => value.SkillId).ToArray(),
                        view.Preview.RecommendedAxis, view.Preview.RecommendedGrade, help });
                });
                preparationProofCaptures++;
            }
        }

        private static void VerifyPreparationVisuals(LovePlusDatePreparationView view, bool help)
        {
            var preview = view.Preview;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Require(preview.Location?.MapTextTable.HasValue == true && preview.Location.MapTextIndex.HasValue,
                "The formal date preview is missing its actual map/TRB owner.");
            Require(PreparationFind(view, "Location Text").GetComponent<Text>().text ==
                text.Resolve(preview.Location.MapTextTable.Value, preview.Location.MapTextIndex.Value),
                "The location label does not use the actual map text resource.");
            Require(PreparationFind(view, "Date Information").GetComponent<LovePlusWindowFrame>() != null &&
                PreparationFind(view, "Ability Details").GetComponent<LovePlusTexturedButton>() != null &&
                PreparationFind(view, "Ability Confirm").GetComponent<LovePlusTexturedButton>() != null,
                "Preparation replaced its common UI components.");
            var information = (RectTransform)PreparationFind(view, "Date Information");
            if (!help)
            {
                var details = (RectTransform)PreparationFind(view, "Ability Details");
                Require(details.parent == information && Mathf.Abs(details.anchoredPosition.x - (-information.rect.width / 2 + 12)) < .1f,
                    "Details must share the recommendation column's left edge inside the information window.");
                var allocation = (RectTransform)PreparationFind(view, "Ability Allocation");
                Require(Mathf.Abs(-allocation.anchoredPosition.y - information.rect.height - 7) < .1f,
                    "The allocation block retained unnecessary space below the information window.");
            }
            var baseline = PreparationEdgesIn((RectTransform)PreparationFind(view, "Location Caption"), information).x;
            foreach (var titleName in new[] { "Plan Heading", "Reward Heading" })
            {
                var label = PreparationFind(view, titleName).GetComponentInChildren<Text>();
                Require(Mathf.Abs(PreparationEdgesIn(label.rectTransform, information).x - baseline) < .1f,
                    "An information heading adds an extra left inset instead of sharing the caption baseline.");
            }
            for (var i = 0; i < 12; i++)
            {
                var slot = preview.PlanSlots[i]; var image = PreparationFind(view, "Plan Icon " + i).GetComponent<RawImage>();
                Require(image.gameObject.activeSelf == !slot.IsEmpty, "Plan icon visibility differs from the original effect slot.");
                if (!slot.IsEmpty) Require(image.texture == LovePlusDatePreparationAssets.PlanIcon(slot.IconIndex.Value) &&
                    image.uvRect == LovePlusDatePreparationAssets.PlanIconUv(slot.IconIndex.Value),
                    "A plan slot does not show its original icon/UV mapping.");
            }
            for (var i = 0; i < 3; i++)
                Require(PreparationFind(view, "Reward Text " + i).GetComponent<Text>().text == (i < preview.Rewards.Count ?
                    text.Resolve(preview.Rewards[i].TitleTable, preview.Rewards[i].TitleIndex) : string.Empty),
                    "A reward row does not use its actual skill TRB ID.");
            var recommendations = view.GetComponentsInChildren<RawImage>(true)
                .Where(value => value.name.StartsWith("Recommended Heart ", StringComparison.Ordinal) && value.gameObject.activeSelf).ToArray();
            Require(recommendations.Length == (preview.RecommendedAxis.HasValue ? preview.RecommendedGrade ?? 0 : 0),
                "The recommended grade is truncated or has extra hearts.");
            foreach (var image in recommendations)
                Require(image.texture == LovePlusDatePreparationAssets.RecommendationHeart(preview.RecommendedAxis.Value),
                    "The recommended heart uses the wrong original ability axis.");
            for (var axis = 0; axis < 4; axis++)
                for (var i = 1; i <= preparationProofAvailable[axis]; i++)
                {
                    var graphic = PreparationFind(view, "Ability Heart " + axis + " " + i).GetComponent<LovePlusDatePowerHeartGraphic>();
                    var selected = (bool)typeof(LovePlusDatePowerHeartGraphic).GetField("selected", Private).GetValue(graphic);
                    Require(selected == (i <= view.Selected[axis]), "Heart graphics do not show the actual selected prefix.");
                }
            Require(view.HelpVisible == help && !view.NoticeVisible, "The preparation child-overlay state is wrong.");
            if (!help) return;
            var frame = PreparationFind(view, "Ability Help Window").GetComponent<LovePlusWindowFrame>();
            Require((LovePlusWindowStyle)typeof(LovePlusWindowFrame).GetField("style", Private).GetValue(frame) == LovePlusWindowStyle.TelephoneGray,
                "Detailed explanations did not use the common TelephoneGray window.");
            var scroll = PreparationHelpScroll(view);
            Require(scroll != null && scroll.viewport.GetComponent<RectMask2D>() != null &&
                scroll.content.childCount == 18 && scroll.content.rect.height > scroll.viewport.rect.height,
                "The native18 explanations did not use the common clipped scrolling viewport.");
            var fullyVisible = 0;
            foreach (var entry in preview.Details)
            {
                var row = PreparationFind(view, "Ability Help Entry " + entry.EffectId);
                Require(row.GetComponent<LovePlusRoundedRectGraphic>() != null &&
                    row.GetComponentsInChildren<LovePlusRoundedRectGraphic>().Length == 1,
                    "A detailed explanation was split into multiple background cards.");
                Require(((RectTransform)row).rect.width >= scroll.viewport.rect.width - 3 &&
                    ((RectTransform)row).rect.width <= scroll.viewport.rect.width,
                    "An explanation card does not fill its viewport or is clipped horizontally.");
                var edges = PreparationEdgesIn((RectTransform)row, frame.rectTransform);
                // Compare with TelephoneGray's visible frame rather than its
                //asymmetric transparent source canvas (left1.3/right5).
                var leftGap = edges.x - (frame.rectTransform.rect.xMin + 1.3f);
                var rightGap = frame.rectTransform.rect.xMax - 5 - edges.y;
                Require(Mathf.Abs(leftGap - rightGap) < .15f,
                    "Explanation card gaps differ at the visible left/right frame.");
                Require(row.GetComponentsInChildren<Text>().Single(value => value.name == "Help Title").text == text.Resolve(entry.TitleTable, entry.TitleIndex) &&
                    row.GetComponentsInChildren<Text>().Single(value => value.name == "Help Description").text == text.Resolve(entry.BodyTable, entry.BodyIndex),
                    "Detailed explanation text does not match its original title/body TRB IDs.");
                var icon = row.GetComponentInChildren<RawImage>();
                Require(icon.texture == LovePlusDatePreparationAssets.PlanIcon(entry.IconIndex) &&
                    icon.uvRect == LovePlusDatePreparationAssets.PlanIconUv(entry.IconIndex),
                    "Detailed explanation uses the wrong original icon/UV.");
                if (PreparationVerticallyVisible((RectTransform)row, scroll.viewport)) fullyVisible++;
            }
            Require(scroll.viewport.rect.height >= 3 * 75 + 2 * 7 && scroll.viewport.rect.height < 4 * 75 + 3 * 7 &&
                fullyVisible <= 3 && (scroll.verticalNormalizedPosition > .99f ? fullyVisible == 3 : fullyVisible >= 2),
                "The help viewport is not a three-card view (the final page may include its original bottom padding).");
        }

        private static bool PreparationVerticallyVisible(RectTransform item, RectTransform viewport)
        {
            var corners = new Vector3[4]; item.GetWorldCorners(corners);
            var first = viewport.InverseTransformPoint(corners[0]);
            var last = viewport.InverseTransformPoint(corners[2]);
            return first.y >= viewport.rect.yMin - .1f && last.y <= viewport.rect.yMax + .1f;
        }

        private static Vector2 PreparationEdgesIn(RectTransform item, RectTransform relativeTo)
        {
            var corners = new Vector3[4]; item.GetWorldCorners(corners);
            return new Vector2(relativeTo.InverseTransformPoint(corners[0]).x,
                relativeTo.InverseTransformPoint(corners[2]).x);
        }

        private static void VerifyPreparationGift(LovePlusLoverDateSession session, GameObject gift)
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            Require(preparationProofConfirmed && session.Preparation.AbilitySelected &&
                session.Preparation.SelectedGrades.SequenceEqual(PreparationProofTarget) && session.Preparation.Power != null &&
                runtime.RegisteredAsyncCommands.Contains(968u) && runtime.PendingTicket != null &&
                Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, runtime.PendingTicket),
                "The natural135/native1 path did not publish the chosen grades and reach the original968 gift wait.");
            foreach (var height in new[] { 1280, 1592 })
            {
                LovePlusScenarioCapture.Capture(demo, output, "preparation-following-gift-" + height, 720, height, verify: () =>
                {
                    Require(gift.activeInHierarchy && gift.GetComponent<LovePlusInventoryPanelUi>() != null &&
                        gift.GetComponentsInChildren<Button>().Any(value => value.name == "Calling Date Gift " + FixtureGift),
                        "The actual gift UI did not show the shared inventory panel and fixture gift candidate.");
                    Require(gift.GetComponentsInChildren<LovePlusTexturedButton>().Count(value =>
                        value.name == "Gift Cancel" || value.name == "Gift Confirm") == 2,
                        "The following original gift UI lost its common arced controls.");
                    var binding = Get<object>("loverGiftSelection");
                    Require(binding != null, "The actual968 selection owner is absent.");
                    var selection = (LovePlusLoverGiftSelection)binding.GetType().GetField("Selection").GetValue(binding);
                    Require(selection.Active && !selection.Ready, "The focused proof selected or published a gift.");
                });
                preparationProofCaptures++;
            }
            preparationProofStep = 6;
            WritePreparationProof(true);
            Finish();
        }

        private static void WritePreparationProof(bool passed)
        {
            File.WriteAllText(Path.Combine(output, "date-preparation-ui-proof.json"), JsonConvert.SerializeObject(new
            {
                passed, focused = true, realDateSession = preparationProofSession != null,
                native = 135, followingNative = 968, selected = PreparationProofTarget,
                available = preparationProofAvailable, pointerClicks = preparationProofClicks,
                pointerScrolls = preparationProofScrolls, shortScreenScrolled = preparationProofShortScrolled,
                captures = preparationProofCaptures, confirmedReadyBeforePoll = preparationProofConfirmed,
                observations = preparationProofObservations,
                scope = "Actual Home/p900 native135; original pure preview, 18 TRB/icon explanations and true pointer input at720x1280/1592. Confirm only stages its input; Core drives original native1 to actual968 gift UI. No full-date, gift commit, device or APK claim."
            }, Formatting.Indented));
        }
    }
}
