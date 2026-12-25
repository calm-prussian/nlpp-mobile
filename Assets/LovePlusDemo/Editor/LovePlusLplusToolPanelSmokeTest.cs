using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusToolPanelSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = new GameObject("Lplus Tool UI Checks", typeof(RectTransform), typeof(Canvas));
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                string Text(int category, int id) => category == 0x23 ? catalog.Resolve(0x1901,
                    LovePlusLplusPresentation.DialogTextIndex(category, id)) : catalog.Resolve((ushort)category, id);
                var shared = LovePlusLplusSharedState.NativeConstructor(); shared.WriteU8(0x58, 127);
                var now = new DateTime(2026, 11, 16, 8, 12, 34);
                using var tools = new LovePlusLplusTimeTools(shared, () => now, () => 1);
                using (var panel = new LovePlusLplusToolPanel(root.transform, font,
                    new LovePlusLplusToolMenu(shared, tools, () => now), Text))
                {
                    Need(Find(panel, "Lplus Tool Item 0").GetComponent<LovePlusOptionMenuItem>().Label.text == "设置" &&
                        Find(panel, "Lplus Tool Item 1").GetComponent<LovePlusOptionMenuItem>().Label.text == "请求女朋友" &&
                        Find(panel, "Lplus Tool Item 2").GetComponent<LovePlusOptionMenuItem>().Label.text == "和女朋友一起玩",
                        "Main L+ menu does not expose the requested three captions.");
                    Need(panel.Root.GetComponent<Image>().color.a == 0 &&
                        panel.Root.GetComponent<Image>().raycastTarget &&
                        panel.Root.GetComponentsInChildren<LovePlusWindowFrame>().Length == 0,
                        "The L+ menu must block background input without hiding the actor in an opaque window.");
                    Need(Find(panel, "Lplus Tool Back") is LovePlusTexturedButton,
                        "L+ menu Back did not use the shared arced action.");
                    Click(panel, "Lplus Tool Item 0");
                    Need(Find(panel, "Lplus Tool Setting 0").interactable, "Recognition UI should be enabled when speech recognition is available.");
                    for (var i = 0; i < 5; i++)
                    {
                        var row = Find(panel, "Lplus Tool Setting " + i);
                        Need(row is LovePlusOptionMenuItem && row.GetComponentInChildren<LovePlusLplusMenuFrame>() != null &&
                            row.GetComponentsInChildren<LovePlusLplusMenuIndicator>()
                            .Any(value => value.name == "Lplus Setting Indicator"),
                            "The setting row lost its shared option skin or visible state indicator: " + i);
                    }
                    Need(Find(panel, "Lplus Tool Settings Cancel") is LovePlusTexturedButton &&
                        Find(panel, "Lplus Tool Settings Apply") is LovePlusTexturedButton,
                        "Settings actions did not use the shared arced controls.");
                    var retired = Find(panel, "Lplus Tool Setting 1");
                    var before = shared.ToNativePayload(); Click(panel, "Lplus Tool Settings Cancel"); retired.onClick.Invoke();
                    Need(before.SequenceEqual(shared.ToNativePayload()), "Cancelled/old settings UI wrote shared data.");
                    Click(panel, "Lplus Tool Item 0");
                    Click(panel, "Lplus Tool Setting 0");
                    Click(panel, "Lplus Tool Setting 1");
                    Click(panel, "Lplus Tool Settings Apply");
                    Need((shared.Flags & 0x300000) == 0x300000, "Real settings buttons did not apply flags.");
                    Click(panel, "Lplus Tool Item 1"); Click(panel, "Lplus Tool Item 10");
                    Click(panel, "Lplus Tool Alarm Day 0"); Click(panel, "Lplus Tool Alarm Days Apply");
                    Click(panel, "Lplus Clock Plus 0"); Click(panel, "Lplus Clock Plus 1"); Click(panel, "Lplus Clock Plus 2");
                    Click(panel, "Lplus Tool Clock Apply");
                    Need(panel.Complete && panel.PendingRequestItem == 10 && tools.AlarmTime.Hour == 9 &&
                        tools.AlarmTime.Minute == 13 && tools.AlarmTime.Second == 35 && !panel.Root.activeSelf,
                        "Actual alarm controls did not close/queue original request.");
                }
                using (var panel = new LovePlusLplusToolPanel(root.transform, font,
                    new LovePlusLplusToolMenu(shared, tools, () => now), Text))
                {
                    Click(panel, "Lplus Tool Item 1"); Click(panel, "Lplus Tool Item 9"); Click(panel, "Lplus Clock Plus 2");
                    Click(panel, "Lplus Tool Clock Apply");
                    Need(panel.PendingRequestItem == 9 && shared.ReadI64(0x20) == 1000000000L,
                        "Actual timer controls did not commit1s.");
                }
                using (var panel = new LovePlusLplusToolPanel(root.transform, font,
                    new LovePlusLplusToolMenu(shared, tools, () => now), Text))
                {
                    Click(panel, "Lplus Tool Item 1");
                    Need(tools.TimerEnabled && !panel.Root.GetComponentsInChildren<Text>()
                        .Any(x => x.name == "Lplus Timer Remaining"), "Request list duplicated the shared countdown HUD.");
                    Click(panel, "Lplus Tool Back");
                    Click(panel, "Lplus Tool Item 2");
                    foreach (var raw in new[] { 25, 26, 27 })
                        Need(panel.Root.GetComponentsInChildren<Button>().Single(x => x.name == "Lplus Tool Item " + raw).interactable,
                            "Unlocked mini-game should be selectable in L+ Tool Menu.");
                    Click(panel, "Lplus Tool Item 24"); Need(panel.PendingRequestItem == 24, "Actual request was not queued.");
                }
                foreach (var raw in new[] { 25, 26, 27 })
                {
                    using var gamePanel = new LovePlusLplusToolPanel(root.transform, font,
                        new LovePlusLplusToolMenu(shared, tools, () => now), Text);
                    Click(gamePanel, "Lplus Tool Item 2");
                    Click(gamePanel, "Lplus Tool Item " + raw);
                    Need(gamePanel.PendingRequestItem == raw, "Unlocked L+ mini-game request was not queued: " + raw);
                }
                var preferences=shared.ToNativePayload();
                using (var panel=new LovePlusLplusToolPanel(root.transform,font,
                    new LovePlusLplusToolMenu(shared,tools,()=>now,lowBatteryReminderAvailable:()=>false),Text))
                {
                    Click(panel,"Lplus Tool Item 0");
                    var battery=Find(panel,"Lplus Tool Setting 3");
                    Need(!battery.interactable && battery.GetComponentInChildren<Text>().text.Contains("设备不提供电量"),
                        "Unsupported-device battery setting was presented as an available reminder.");
                    Click(panel,"Lplus Tool Settings Apply");
                    Need(preferences.SequenceEqual(shared.ToNativePayload()),"Unsupported battery capability changed the saved preference.");
                }
                VerifyResponsiveLayout(root.transform, font, Text);
                Debug.Log("LOVEPLUS_LPLUS_TOOL_PANEL_PASS checks=" + checks + " actual-common-buttons/settings/alarm/timer/raw-request/retired-UI; pixels=0 device=0");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void VerifyResponsiveLayout(Transform parent, Font font, Func<int, int, string> text)
        {
            var host = new GameObject("Lplus Tool Layout Surface", typeof(RectTransform));
            var surface = (RectTransform)host.transform; surface.SetParent(parent, false);
            try
            {
                foreach (var size in new[] { new Vector2(200, 320), new Vector2(240, 320),
                    new Vector2(240, 540), new Vector2(320, 320), new Vector2(320, 400) })
                {
                    surface.sizeDelta = size;
                    var shared = LovePlusLplusSharedState.NativeConstructor();
                    var clock = new DateTime(2026, 11, 19, 16, 11, 0);
                    using var tools = new LovePlusLplusTimeTools(shared, () => clock, () => 4);
                    using var panel = new LovePlusLplusToolPanel(surface, font,
                        new LovePlusLplusToolMenu(shared, tools, () => clock), text);
                    Click(panel, "Lplus Tool Item 0");
                    Canvas.ForceUpdateCanvases();
                    var rows = (RectTransform)panel.Root.transform.Find("Lplus Tool Window/Lplus Tool Rows");
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
                    var layout = rows.GetComponent<LovePlusLplusMenuLayout>();
                    Need(layout != null && layout.padding.top > 0,
                        "L+ settings did not move below the old centered position at " + size);
                    for (var i = 0; i < 5; i++)
                    {
                        var row = (RectTransform)Find(panel, "Lplus Tool Setting " + i).transform;
                        var bounds = Bounds(row, surface);
                        Need(bounds.xMin >= surface.rect.xMin + 7.9f && bounds.xMax <= surface.rect.xMax - 7.9f &&
                            bounds.yMin >= surface.rect.yMin + 45.9f && bounds.yMax <= surface.rect.yMax - 43.9f &&
                            row.rect.width <= 218.1f,
                            "Five-setting layout escaped the safe area or footer at " + size + ": " + i + "/" + bounds);
                    }
                    var first = Bounds((RectTransform)Find(panel, "Lplus Tool Setting 0").transform, surface);
                    var last = Bounds((RectTransform)Find(panel, "Lplus Tool Setting 4").transform, surface);
                    var oldCenter = (46 - 44) / 2f;
                    Need((first.yMax + last.yMin) / 2 < oldCenter - 15.9f,
                        "L+ settings stack was not visibly lowered at " + size);
                    var back = (RectTransform)Find(panel, "Lplus Tool Settings Cancel").transform;
                    var apply = (RectTransform)Find(panel, "Lplus Tool Settings Apply").transform;
                    Need(back.anchorMin == Vector2.zero && back.pivot == Vector2.zero &&
                        apply.anchorMin == new Vector2(1, 0) && apply.pivot == new Vector2(1, 0) &&
                        back.anchoredPosition == Vector2.zero && apply.anchoredPosition == Vector2.zero,
                        "Footer actions did not stay at the two bottom safe-area corners.");
                    Click(panel, "Lplus Tool Settings Cancel");
                    Click(panel, "Lplus Tool Item 1"); Click(panel, "Lplus Tool Item 9");
                    Canvas.ForceUpdateCanvases();
                    var popup = panel.Root.GetComponentInChildren<LovePlusLplusClockPopup>();
                    var popupBounds = Bounds((RectTransform)popup.transform, surface);
                    Need(((RectTransform)popup.transform).sizeDelta == new Vector2(190, 80) &&
                        popup.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Hours").fontSize == 18 &&
                        popup.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Separator 0").fontSize == 16,
                        "Clock popup dimensions or four-point type reduction were not applied.");
                    Need(popupBounds.xMin >= surface.rect.xMin + 7.9f && popupBounds.xMax <= surface.rect.xMax - 7.9f &&
                        popupBounds.yMin >= surface.rect.yMin + 53.9f && popupBounds.yMax < surface.rect.center.y,
                        "Clock popup did not fit the lower safe area at " + size + ": " + popupBounds);
                    Need(popup.GetComponentsInChildren<LovePlusUiNavigationArrow>().Length == 6 &&
                        popup.GetComponentsInChildren<RawImage>().Any(x => x.name == "Lplus Clock Timer Icon" &&
                            x.texture == LovePlusLplusStatusArt.Load("timer-dialog") &&
                            LovePlusBuildPreflightAudit.MatchesApprovedDimensions(x.texture as Texture2D, 1632, 1344, 512)),
                        "Clock popup did not use approved artwork and shared HD arrows.");
                    var retiredArrow = Find(panel, "Lplus Clock Plus 1");
                    Click(panel, "Lplus Clock Plus 1"); retiredArrow.onClick.Invoke();
                    Need(panel.Menu.DraftClock.Minute == 1, "Retired clock arrow changed the live draft.");
                    Click(panel, "Lplus Tool Clock Back"); Click(panel, "Lplus Tool Item 1"); Click(panel, "Lplus Tool Item 10");
                    Click(panel, "Lplus Tool Alarm Day 0"); Click(panel, "Lplus Tool Alarm Days Apply");
                    Need(panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Period").text == "PM" &&
                        panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Hours").text == "04",
                        "Alarm clock did not show its actual time in 12-hour format.");
                    for (var i = 0; i < 8; i++) Click(panel, "Lplus Clock Plus 0");
                    Need(panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Period").text == "AM" &&
                        panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Hours").text == "12",
                        "Alarm clock midnight rollover did not update AM and the hour together.");
                    for (var i = 0; i < 12; i++) Click(panel, "Lplus Clock Plus 0");
                    Need(panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Period").text == "PM" &&
                        panel.Root.GetComponentsInChildren<Text>().Single(x => x.name == "Lplus Clock Hours").text == "12",
                        "Alarm clock noon rollover did not update PM and the hour together.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private static Rect Bounds(RectTransform rect, RectTransform relativeTo)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var min = (Vector2)relativeTo.InverseTransformPoint(corners[0]);
            var max = (Vector2)relativeTo.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        private static Button Find(LovePlusLplusToolPanel panel, string name) => panel.Root.GetComponentsInChildren<Button>(true)
            .Single(x => x.gameObject.activeInHierarchy && x.name == name);
        private static void Click(LovePlusLplusToolPanel panel, string name)
        { var button = Find(panel, name); Need(button.interactable, "Button is disabled: " + name); button.onClick.Invoke(); }
        private static void Need(bool value, string reason)
        { checks++; if (!value) throw new InvalidOperationException(reason); }
    }
}
