using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleNativeUiSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        public static void Run()
        {
            var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                Path.Combine(Application.dataPath, "..", "unity-assets", "content", "LovePlusDemo", "Runtime", "title_presentation_pack_v1.json")));
            var root = new GameObject("Isolated Title Native UI", typeof(RectTransform));
            try
            {
                CanvasGroup Group(string name)
                {
                    var value = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
                    value.transform.SetParent(root.transform, false);
                    return value.GetComponent<CanvasGroup>();
                }
                var intro = Group("Intro");
                var logoGroup = Group("Logo Layer");
                var touch = Group("Touch");
                var surface = Group("Touch Surface");
                var menu = Group("Menu");
                var componentRoots = new Dictionary<string, RectTransform>();
                LovePlusBclanPanePlayer Player(LovePlusTitleStateAComponent asset)
                {
                    var value = new GameObject(asset.name, typeof(RectTransform));
                    value.transform.SetParent(root.transform, false);
                    var rect = value.GetComponent<RectTransform>();
                    rect.localRotation = Quaternion.Euler(0, 0, asset.rotation_z);
                    componentRoots[asset.name] = rect;
                    var factory = typeof(LovePlusDemoBootstrap).GetMethod("CreateTitleLayoutPanes", BindingFlags.Static | BindingFlags.NonPublic);
                    return (LovePlusBclanPanePlayer)factory.Invoke(null, new object[] {
                        asset.layout, value.GetComponent<RectTransform>(), "LovePlusDemo/UI/Title/",
                        asset.acts.Values.ToArray() });
                }
                var logo = Player(pack.state_a.logo);
                var text = Player(pack.state_a.touch);
                var copyright = Player(pack.state_a.copyright);
                var horizontal = Player(pack.common_background.horizontal_line);
                var vertical = Player(pack.common_background.vertical_line);
                var marks = Player(pack.common_background.highlight_marks);
                var heading = Player(pack.menu.heading);
                var buttons = Enumerable.Range(0, 6).Select(_ => Player(pack.menu.button)).ToArray();
                var captions = root.GetComponentsInChildren<UnityEngine.UI.Text>(true);
                if (!captions.Any(caption => caption.text == "Touch Start") ||
                    !captions.Any(caption => caption.text == "V" + Application.version) ||
                    !captions.Any(caption => caption.text == "©2014 Konami Digital Entertainment") ||
                    captions.Any(caption => caption.GetComponent<UnityEngine.UI.Outline>()?.effectColor != Color.white))
                    throw new UnityException("Title captions must be live text with white outlines and the application version.");
                var controller = root.AddComponent<LovePlusTitlePresentationController>();
                var dispatches = 0;
                var overlays = 0;
                var sounds = new System.Collections.Generic.List<uint>();
                controller.Initialize(root, intro, touch, surface, menu, Array.Empty<RectTransform>(),
                    Array.Empty<UnityEngine.UI.Image>(), Array.Empty<RectTransform>(), null, null,
                    null, null, null, sounds.Add, result =>
                    {
                        if (result.Selection == 1 && (!horizontal.Finished || Span("horizontal-line", "Pic_Tit_back_WL").x > .001f))
                            throw new UnityException("Story dispatch cuts the portrait white-strip close before its final frame.");
                        dispatches++;
                    }, selection =>
                    {
                        if (selection != 0) return false;
                        overlays++;
                        controller.SetMenuSuspended(true);
                        return true;
                    });
                controller.RegisterStateAAnimation(logo, pack.state_a.logo.animation, text, pack.state_a.touch.animation,
                    copyright, pack.state_a.copyright.animation,
                    componentRoots["touch"].GetComponentsInChildren<CanvasGroup>(true)
                        .Single(group => group.name == "Pic_btn01_text"));
                controller.RegisterCommonBackgroundAnimation(horizontal, pack.common_background.horizontal_line.animation,
                    vertical, pack.common_background.vertical_line.animation, marks, pack.common_background.highlight_marks.animation);
                controller.RegisterTitleLogoLayer(logoGroup);
                controller.RegisterOriginalUiActs(pack, buttons, heading);
                void Frames(int count) { for (var index = 0; index < count; index++) controller.AdvancePresentation(1f / 60f); }
                object Playing(LovePlusBclanPanePlayer player) => typeof(LovePlusBclanPanePlayer)
                    .GetField("document", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
                void Require(bool value, string message) { if (!value) throw new UnityException(message); }
                Require(captions.Single(caption => caption.name == "Application Version").fontSize ==
                        captions.Single(caption => caption.name == "Copyright Text").fontSize,
                    "Title version and copyright font sizes differ.");
                Vector2 Span(string component, string pane)
                {
                    var rect = componentRoots[component].GetComponentsInChildren<RectTransform>(true)
                        .Single(item => item.name == pane);
                    var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                    return new Vector2(corners.Max(point => point.x) - corners.Min(point => point.x),
                        corners.Max(point => point.y) - corners.Min(point => point.y));
                }

                controller.Show(new DateTime(2026, 11, 16), false, true, 7);
                Require(controller.UsesOriginalUiTransitions, "Original UI transition binding is missing.");
                for (var frame = 0; frame < 225; frame++)
                {
                    controller.AdvancePresentation(1f / 60f);
                    if (controller.Phase == LovePlusTitlePhase.TouchStart && controller.OriginalUiState == "Intro")
                    {
                        controller.OnTouchStart();
                        Require(controller.OriginalUiState == "Intro", "Fixed flow timer exposed touch before the original Logo finished.");
                    }
                }
                Require(controller.Phase == LovePlusTitlePhase.TouchStart && controller.OriginalUiState == "Touch", "Original line/logo entrance did not reach Touch.");
                Require(ReferenceEquals(Playing(horizontal), pack.common_background.horizontal_line.Act(0)) &&
                        ReferenceEquals(Playing(vertical), pack.common_background.vertical_line.Act(3)), "Original line idle acts were not selected after entrance.");
                var idlePane = componentRoots["touch"].GetComponentsInChildren<CanvasGroup>(true)
                    .Single(group => group.name == "Pic_btn01_text");
                controller.OnTouchPressed();
                controller.OnTouchPressed();
                controller.OnTouchReleased(false);
                Require(sounds.SequenceEqual(new[] { 0x01000318u }),
                    "Touch Start must request M_SELECT on a single press, even if released outside.");
                var firstHidden = -1;
                var nextHidden = -1;
                var fullVisibleAgain = false;
                var hiddenFrames = 0;
                for (var frame = 0; frame < 420; frame++)
                {
                    Frames(1);
                    Require(idlePane.transform.localScale == Vector3.one, "Idle Touch Start changes its text scale.");
                    if (idlePane.alpha < .001f)
                    {
                        hiddenFrames++;
                        if (firstHidden < 0) firstHidden = frame;
                        else if (fullVisibleAgain && nextHidden < 0) nextHidden = frame;
                    }
                    else if (firstHidden >= 0 && idlePane.alpha > .99f) fullVisibleAgain = true;
                }
                Require(firstHidden >= 0 && hiddenFrames >= 24,
                    "Idle Touch Start never fully hides, or its hidden interval is too short.");
                Require(nextHidden - firstHidden >= 200 && nextHidden - firstHidden <= 220,
                    "Idle Touch Start does not repeat at the requested slow pace.");
                controller.OnTouchPressed();
                Require(ReferenceEquals(Playing(text), pack.state_a.touch.Act(2)), "Touch press did not select its original act.");
                typeof(LovePlusBclanPanePlayer).GetMethod("Sample", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(text, new object[] { 9f });
                var touchPane = componentRoots["touch"].GetComponentsInChildren<RectTransform>(true)
                    .Single(rect => rect.name == "Pic_btn01_text");
                Require(Mathf.Abs(touchPane.GetComponent<CanvasGroup>().alpha - 128f / 255f) < .001f &&
                        Mathf.Abs(touchPane.localScale.y - .7f) < .001f,
                    "Live Touch text lost the original press alpha or scale.");
                controller.OnTouchReleased(false);
                Require(ReferenceEquals(Playing(text), pack.state_a.touch.Act(1)), "Cancelled touch did not restore idle.");
                Require(touchPane.GetComponent<CanvasGroup>().alpha == 1 && touchPane.localScale == Vector3.one,
                    "Cancelled touch left its live caption dimmed or compressed.");
                var bandHeight = Span("vertical-line", "Pic_Tit_back_WLv").y;
                var uprightWidth = Span("horizontal-line", "Pic_Tit_back_WL").x;
                controller.OnTouchStart();
                for (var frame = 0; frame < 10; frame++)
                {
                    Frames(1);
                    Require(Mathf.Abs(Span("vertical-line", "Pic_Tit_back_WLv").y - bandHeight) < .001f,
                        "Touch Start collapsed the horizontal white band after portrait rotation.");
                }
                Require(Span("horizontal-line", "Pic_Tit_back_WL").x < uprightWidth * .6f,
                    "Touch Start did not close the portrait vertical white line.");
                Require(controller.Phase == LovePlusTitlePhase.TouchStart && !menu.gameObject.activeSelf, "Menu opened before the original logo/line exit completed.");
                Frames(40);
                Require(controller.OriginalMenuReady && logoGroup.alpha == 0f, "Original menu entrance failed or logo remained visible.");
                Require(text.Finished && touchPane.GetComponent<CanvasGroup>().alpha < .001f,
                    "Confirmed Touch Start exit replayed its release loop while waiting for TitleGirl.");
                Require(Mathf.Abs(Span("vertical-line", "Pic_Tit_back_WLv").y - bandHeight) < .001f &&
                        Mathf.Abs(Span("horizontal-line", "Pic_Tit_back_WL").x - uprightWidth) < .001f,
                    "Menu entrance did not restore the upright strip while preserving the horizontal band.");
                Require(Mathf.Abs(Span("vertical-line", "Pic_Tit_back_WLv").y - bandHeight) < .001f &&
                        Mathf.Abs(Span("horizontal-line", "Pic_Tit_back_WL").x - uprightWidth) < .001f,
                    "Menu entrance changed the horizontal band or failed to reopen the vertical line.");
                Require(buttons.All(button => ReferenceEquals(Playing(button), pack.menu.button.Act(1))),
                    "Idle Title items must not retain the selected/pressed pose.");
                Require(sounds.SequenceEqual(new[] { 0x01000318u, 0x01000318u }),
                    "Touch exit must not request another sound.");
                controller.OnMenuPressed(2, 17);
                Require(controller.SelectedMenuIndex == 2 && ReferenceEquals(Playing(buttons[2]), pack.menu.button.Act(2)),
                    "Actual down did not use original pressed act.");
                controller.OnMenuReleased(2, 17);
                Require(buttons.All(button => ReferenceEquals(Playing(button), pack.menu.button.Act(1))),
                    "Release did not restore the original idle poses.");
                Require(sounds.Count == 2, "Menu focus and release must be silent.");
                controller.OnMenuButton(0);
                Require(sounds.Last() == 0x0100031au && sounds.Count == 3,
                    "Title options must confirm with KETTEI.");
                Require(ReferenceEquals(Playing(buttons[0]), pack.menu.button.Act(4)) && overlays == 0, "Settings bypassed original confirmation.");
                Frames(3);
                Require(overlays == 1 && !menu.gameObject.activeSelf && controller.Phase == LovePlusTitlePhase.Menu, "Settings overlay lost its title owner.");
                controller.SetMenuSuspended(false);
                controller.OnMenuButton(1);
                Require(dispatches == 0 && !controller.OriginalMenuReady, "Returning menu accepted input before entrance.");
                Frames(11);
                Require(!controller.OriginalMenuReady, "Original 12-tick menu control completed early.");
                Frames(2);
                Require(controller.OriginalMenuReady, "Returning menu did not restore interaction.");
                var preparedStories = 0;
                var storyDataReady = false;
                controller.RegisterStoryContentPreparation(() => preparedStories++, () => storyDataReady, () => { });
                controller.OnMenuButton(1);
                controller.OnMenuButton(2);
                Require(sounds.Last() == 0x01000317u && sounds.Count == 4,
                    "Story mode must confirm once with M_KETTEI.");
                Frames(3);
                Require(controller.Phase == LovePlusTitlePhase.Exiting && dispatches == 0 &&
                        ReferenceEquals(Playing(buttons[1]), pack.menu.button.Act(5)), "Menu exit did not wait for original confirmation and exit acts.");
                Frames(10);
                Require(dispatches == 0, "Original exit control completed before its 12 ticks.");
                Frames(2);
                Require(dispatches == 0, "Story dispatch must also wait for the independent 21-frame white strip.");
                Frames(60);
                Require(dispatches == 0 && preparedStories == 1 && horizontal.Finished,
                    "Story data preparation duplicated or blocked the animated strip instead of only deferring content dispatch.");
                storyDataReady = true;
                Frames(1);
                Require(dispatches == 1, "Original menu exit did not dispatch exactly once.");
                Frames(30);
                Require(dispatches == 1, "Finished exit dispatched a second time.");

                controller.Show(new DateTime(2026, 11, 16), false, true, 7);
                Frames(225); controller.OnTouchStart(); Frames(50);
                controller.OnMenuButton(1); controller.Hide(); Frames(50);
                Require(dispatches == 1 && controller.Phase == LovePlusTitlePhase.Hidden, "Hiding Title left a pending confirmation callback.");
                Debug.Log("LOVEPLUS_TITLE_NATIVE_UI_SMOKE_PASS: native lines, touch, six buttons, confirmation, overlay, exit and cancellation");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
