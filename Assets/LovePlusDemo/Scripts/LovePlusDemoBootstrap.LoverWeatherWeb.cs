using System;
using System.Collections;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverWeatherWebRoot;
        private LovePlusOriginalWebUi loverOriginalWeb;
        private RectTransform loverWebBody;
        private const uint LoverWebGuideKey = 0x4c570110;
        private static readonly string[] LoverWebTitles = { "约会地点", "活动新闻", "天气信息", "今天的运气" };
        private static readonly string[] LoverWebPictures = { "Web_Top_Spot", "Web_Top_Event", "Web_Top_Weather", "Web_Top_Blood" };
        private static readonly string[] LoverWebTabPictures = { "Web_Tab_Spot", "Web_Tab_Event", "Web_Tab_Weather", "Web_Tab_Fortune" };

        private void HideLoverWeatherWeb()
        {
            if (loverWeatherWebRoot != null) { loverWeatherWebRoot.SetActive(false); Destroy(loverWeatherWebRoot); }
            loverWeatherWebRoot = null; loverOriginalWeb = null; loverWebBody = null;
        }
        private DateTime LoverWebDate => storyModeSession.LoverCurrentDay?.Date ??
            throw new InvalidOperationException("Local Web requires the actual current day.");
        private LovePlusFriendMailTextCatalog WebText => LovePlusFriendMailTextCatalog.LoadFromResources();

        private void CreateLoverWebPage(string title, int selected = -1, bool localSite = false)
        {
            HideLoverHome(); HideLoverWeatherWeb();
            var isLocalSite = localSite || selected >= 0;
            loverWeatherWebRoot = CreateLoverRoomPage("Lover Local Web", title,
                isLocalSite ? canvas.transform : null);
            loverOriginalWeb = loverWeatherWebRoot.AddComponent<LovePlusOriginalWebUi>();
            loverWebBody = (RectTransform)loverWeatherWebRoot.transform;
            // The service picker retains the room. Once opened, the site's skin
            // covers the complete viewport; only its controls own the top/bottom.
            if (!isLocalSite) return;
            EnsureLoverRoomShell();
            // Lyt_Bg uses a white texture with four vertex colours, followed
            // by a constant pale-yellow footer. Preserve that on every TAB.
            var background = loverOriginalWeb.AuthoredPicture("Web background", loverWeatherWebRoot.transform,
                "Lyt_Bg", "Pic_Area_Col_00", Vector2.zero, Vector2.zero);
            Stretch(background);
            var gradient = loverOriginalWeb.AuthoredPicture("Web gradient", loverWeatherWebRoot.transform,
                "Lyt_Bg", "Pic_Area_Col_01", Vector2.zero, Vector2.zero);
            Stretch(gradient);
            gradient.anchorMin = new Vector2(0, 94f / 286f);
            loverWebBody = LovePlusOriginalWebUi.Rect("Web Body", loverWeatherWebRoot.transform,
                Vector2.zero, new Vector2(240, 320));
            loverOriginalWeb.AuthoredPicture("Web Earth", loverWebBody, "Lyt_Bg", "Pic_Top_Earth_00",
                new Vector2(84, 12), new Vector2(192, 192));
            if (selected < 0) BuildLoverLocalWebHeading();
            else BuildLoverLocalWebTabs(selected);
        }

        private RectTransform CreateLoverWebChrome(string name, float height = 48f)
        {
            var chrome = LovePlusOriginalWebUi.Rect(name, loverWeatherWebRoot.transform,
                Vector2.zero, new Vector2(240, height));
            SetTopStretch(chrome, height);
            chrome.gameObject.AddComponent<RectMask2D>();
            return chrome;
        }

        private void BuildLoverLocalWebHeading()
        {
            var chrome = CreateLoverWebChrome("TOWANO.NET Header");
            var header = loverOriginalWeb.Part("Pts_Top_Pnl", chrome, new Vector2(0, -96), name =>
                name != "Null_Top_Pnl_00" && name != "Pic_Bg_Colanm00" && name != "Pic_Bg_Colanm01" &&
                name != "Tab_Mask_00" && !name.StartsWith("Pic_Area_Col_", StringComparison.Ordinal) &&
                name != "Pic_Top_Earth_00");
            loverOriginalWeb.Play(header, "Pts_Top_Pnl_Tag_00");
        }

        private void BuildLoverLocalWebTabs(int selected)
        {
            // Pts_Tab01 colored tab panes (Pic_Col_00..03_01) span y=[78,110] above Pic_Top_Bar_01 y=[72,78],
            // leaving 10px of white Pic_Area_Col_01 at y=[110,120]. Fit the 38px tab strip flush to the top edge.
            const float tabChromeHeight = 38f;
            var chrome = CreateLoverWebChrome("Local Web Tabs", tabChromeHeight);
            var tabs = loverOriginalWeb.Part("Pts_Tab01", chrome, new Vector2(0, -91), configure: (pane, rect) =>
            {
                if (pane.name != "Null_Tab01") return;
                // This original variant is owned by a rotated 3DS screen.
                // Its children already contain the horizontal TAB coordinates.
                rect.anchoredPosition = Vector2.zero;
                rect.localEulerAngles = Vector3.zero;
            });
            loverOriginalWeb.Play(tabs, "Pts_Tab01_Tag_Act" + selected.ToString("00"));
            // Hit areas follow the original selected-width layout and sit over
            // animated pieces, so moving glyphs do not move a touch target.
            var centers = new float[4];
            var edge = -120f;
            for (var index = 0; index < centers.Length; index++)
            {
                var width = index == selected ? 72f : 56f;
                centers[index] = edge + width * .5f;
                var target = LovePlusOriginalWebUi.Rect("Local Web Tab " + index, chrome,
                    new Vector2(centers[index], 0), new Vector2(width, tabChromeHeight));
                var captured = index;
                LovePlusOriginalWebUi.Hit(target, () =>
                {
                    if (captured == selected) return;
                    OpenLoverWebCategory(captured);
                });
                edge += width;
            }
        }
        private void UpdateLoverWebRead(int? page)
        {
            var history = new LovePlusLocalWebReadState(persistentSession.ScenarioState);
            history.Refresh(LoverWebDate);
            if (page.HasValue) history.MarkRead(page.Value, LoverWebDate);
        }
        private void AddLoverWebReturn(string label, Action action)
        {
            var back = LovePlusMyroomBackButton.Create(loverWeatherWebRoot.transform, uiFont, () =>
            {
                if (loverWeatherWebRoot != null && LovePlusMenuSlide.IsPlaying(loverWeatherWebRoot.transform)) return;
                PlayUiSoundEffect(0x0100031bu);
                action();
            }, "Local Web Return", label);
            BindRoomSubmenuPressSound(back);
        }
        private void ShowLoverWeb()
        {
            if (persistentSession.ScenarioState.ReadNativeValue(LoverWebGuideKey) == 0)
            {
                CreateLoverWebPage("WEB");
                var dialog = LovePlusInformationDialog.Create(loverWeatherWebRoot.transform, uiFont,
                    "Web First Guide", Vector2.zero, subtitle: WebText.Resolve(0x1902, 27));
                dialog.ConfigureSysPopupSounds(PlayUiSoundEffect);
                dialog.ShowConfirmation(WebText.Resolve(0x1900, 98), () => ShowLoverWebGuide(0),
                    ReturnToLoverHome, "查看说明", "返回");
                return;
            }
            ShowLoverWebServices();
        }
        private void ShowLoverWebGuide(int page)
        {
            CreateLoverWebPage("WEB");
            var dialog = LovePlusInformationDialog.Create(loverWeatherWebRoot.transform, uiFont, "Web Guide", Vector2.zero);
            dialog.ConfigureSysPopupSounds(PlayUiSoundEffect);
            dialog.ShowAcknowledgement(WebText.Resolve(0x1900, 99 + page), () =>
            {
                if (page == 0) { ShowLoverWebGuide(1); return; }
                persistentSession.ScenarioState.WriteNativeValue(LoverWebGuideKey, 1);
                ShowLoverWebServices();
            }, page == 0 ? "下一页" : "知道了");
        }
        private void ShowLoverWebServices()
        {
            CreateLoverWebPage("WEB"); UpdateLoverWebRead(null);
            var history = new LovePlusLocalWebReadState(persistentSession.ScenarioState);
            var local = CreateLoverWebServiceButton("TOWANO.NET", "TOWANO.NET", 0, ShowLoverLocalWebTop);
            if (Enumerable.Range(0,4).Any(page => history.IsNew(page) == true))
                AddImage("Local Web NEW", local.transform, "LovePlusDemo/UI/Myroom/common_icon_new_RGBA4",
                    new Vector2(-89, 17), new Vector2(32, 12)).raycastTarget = false;
            CreateLoverWebServiceButton("Towano Watcher", "十羽野观察者", 1, ShowLoverTowanoWatcherOverlay, slideBeforeAction: false);
            AddLoverWebReturn("返回", () =>
                LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)loverWeatherWebRoot.transform, ReturnToLoverHome));
        }
        private void ShowLoverTowanoWatcherUnavailableNotice() => ShowLoverTowanoWatcherOverlay(0);
        private void ShowLoverTowanoWatcherOverlay() => ShowLoverTowanoWatcherOverlay(0);

        [Serializable]
        private sealed class TowanoWatcherIssueDocument
        {
            public string title;
            public string date;
            public string body;
        }

        private System.Collections.Generic.List<(string Title, string Body)> LoadTowanoWatcherIssues()
        {
            var issues = new System.Collections.Generic.List<(string Title, string Body)>();
            var roots = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrWhiteSpace(LovePlus.Content.LovePlusExternalContentRoot.DefaultPath))
                roots.Add(System.IO.Path.Combine(LovePlus.Content.LovePlusExternalContentRoot.DefaultPath, "towano-watcher"));
            if (!string.IsNullOrWhiteSpace(LovePlus.Content.LovePlusResources.RomRoot))
            {
                var romParent = System.IO.Path.GetDirectoryName(LovePlus.Content.LovePlusResources.RomRoot.TrimEnd('/', '\\'));
                if (!string.IsNullOrWhiteSpace(romParent))
                    roots.Add(System.IO.Path.Combine(romParent, "towano-watcher"));
            }

            var seenFiles = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in roots)
            {
                if (string.IsNullOrWhiteSpace(dir) || !System.IO.Directory.Exists(dir))
                    continue;
                string[] files;
                try
                {
                    files = System.IO.Directory.GetFiles(dir);
                }
                catch
                {
                    continue;
                }

                foreach (var file in files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var ext = System.IO.Path.GetExtension(file);
                        if (!string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(ext, ".txt", StringComparison.OrdinalIgnoreCase))
                            continue;
                        var full = System.IO.Path.GetFullPath(file);
                        if (!seenFiles.Add(full)) continue;
                        if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
                        {
                            var doc = Newtonsoft.Json.JsonConvert.DeserializeObject<TowanoWatcherIssueDocument>(
                                System.IO.File.ReadAllText(full, System.Text.Encoding.UTF8));
                            if (doc != null && (!string.IsNullOrWhiteSpace(doc.title) || !string.IsNullOrWhiteSpace(doc.body)))
                            {
                                var heading = string.IsNullOrWhiteSpace(doc.title)
                                    ? System.IO.Path.GetFileNameWithoutExtension(full)
                                    : (string.IsNullOrWhiteSpace(doc.date) ? doc.title.Trim() : $"{doc.title.Trim()} ({doc.date.Trim()})");
                                issues.Add((heading, (doc.body ?? string.Empty).Trim()));
                            }
                        }
                        else
                        {
                            var raw = System.IO.File.ReadAllText(full, System.Text.Encoding.UTF8).Trim();
                            if (!string.IsNullOrWhiteSpace(raw))
                            {
                                var lines = raw.Split('\n');
                                var heading = lines[0].Trim();
                                if (string.IsNullOrWhiteSpace(heading) || heading.Length > 36)
                                    heading = System.IO.Path.GetFileNameWithoutExtension(full);
                                issues.Add((heading, raw));
                            }
                        }
                    }
                    catch
                    {
                        // Ignore malformed user archive file and keep remaining issues readable.
                    }
                }
            }
            return issues;
        }

        private void ShowLoverTowanoWatcherOverlay(int issueIndex = 0)
        {
            if (loverWeatherWebRoot == null) return;
            var existing = loverWeatherWebRoot.transform.Find("Towano Watcher Unavailable Modal");
            if (existing != null) Destroy(existing.gameObject);

            var modal = CreateSolidPanel("Towano Watcher Unavailable Modal", loverWeatherWebRoot.transform, new Color(0f, 0f, 0f, 0.28f));
            modal.transform.SetAsLastSibling();

            var issues = LoadTowanoWatcherIssues();
            var readingMonthActive = LovePlusBookMonthSession.IsActiveInSave(persistentSession?.ScenarioState);
            if (issues.Count == 0)
            {
                var statusNote = readingMonthActive ? "\n\n【读书月活动】当前存档已开启读书月话题联动。" : string.Empty;
                var dialog = LovePlusInformationDialog.Create(modal.transform, uiFont, "Towano Watcher Unavailable Dialog", Vector2.zero);
                dialog.ConfigureSysPopupSounds(PlayUiSoundEffect);
                dialog.ShowAcknowledgement(
                    "《十羽野观察者》支持读取离线期刊归档（将 .txt 或 .json 期刊放入外部资源目录 towano-watcher/ 即可阅览）。当前未检测到本地期刊文件。" + statusNote,
                    () =>
                    {
                        if (modal != null) Destroy(modal);
                    },
                    "知道了");
                return;
            }

            var clamped = Mathf.Clamp(issueIndex, 0, issues.Count - 1);
            var current = issues[clamped];
            var card = LovePlusWindowFrame.Create(modal.transform, "Towano Watcher Reader", LovePlusWindowStyle.TelephonePlus,
                new Vector2(0f, 8f), new Vector2(226f, 268f));
            AddText("Watcher Header", card.transform, $"十羽野观察者 · {clamped + 1}/{issues.Count}", 13, Ink,
                new Vector2(0f, 112f), new Vector2(198f, 20f), TextAnchor.MiddleCenter);
            AddText("Watcher Issue Title", card.transform, current.Title, 12, Ink,
                new Vector2(0f, 90f), new Vector2(198f, 20f), TextAnchor.MiddleCenter);

            var bodyScrollObj = CreateRectObject("Watcher Body Viewport", card.transform);
            SetRect((RectTransform)bodyScrollObj.transform, new Vector2(0f, 6f), new Vector2(198f, 138f));
            bodyScrollObj.AddComponent<RectMask2D>();
            bodyScrollObj.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.72f);
            var scroll = bodyScrollObj.AddComponent<ScrollRect>();
            scroll.viewport = (RectTransform)bodyScrollObj.transform;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var contentObj = CreateRectObject("Watcher Body Content", bodyScrollObj.transform);
            var contentRect = (RectTransform)contentObj.transform;
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            var bodyLabel = AddText("Watcher Body Text", contentObj.transform, current.Body, 11, Ink,
                Vector2.zero, new Vector2(186f, 130f), TextAnchor.UpperLeft);
            bodyLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyLabel.verticalOverflow = VerticalWrapMode.Overflow;
            Canvas.ForceUpdateCanvases();
            var contentHeight = Mathf.Max(138f, bodyLabel.preferredHeight + 16f);
            contentRect.sizeDelta = new Vector2(0f, contentHeight);
            bodyLabel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            bodyLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            bodyLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
            bodyLabel.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            bodyLabel.rectTransform.sizeDelta = new Vector2(186f, contentHeight - 12f);
            scroll.content = contentRect;
            scroll.verticalNormalizedPosition = 1f;

            if (issues.Count > 1)
            {
                CreateSizedTextButton(card.transform, "上一期", new Vector2(-64f, -86f), new Vector2(68f, 26f), 11,
                    () => ShowLoverTowanoWatcherOverlay((clamped - 1 + issues.Count) % issues.Count));
                CreateSizedTextButton(card.transform, "下一期", new Vector2(0f, -86f), new Vector2(68f, 26f), 11,
                    () => ShowLoverTowanoWatcherOverlay((clamped + 1) % issues.Count));
            }
            CreateSizedTextButton(card.transform, "关闭", new Vector2(issues.Count > 1 ? 68f : 0f, -86f), new Vector2(68f, 26f), 11,
                () =>
                {
                    if (modal != null) Destroy(modal);
                });
        }
        private LovePlusOptionMenuItem CreateLoverWebServiceButton(string name, string label, int index, Action action, bool slideBeforeAction = true)
        {
            var button = LovePlusOptionMenuItem.CreatePatterned(loverWeatherWebRoot.transform, uiFont, name, label,
                LovePlusOptionMenuItem.PatternedRowPosition(index, 2), () =>
                {
                    if (loverWeatherWebRoot != null && LovePlusMenuSlide.IsPlaying(loverWeatherWebRoot.transform)) return;
                    PlayUiSoundEffect(0x0100031au);
                    if (action == null) return;
                    if (slideBeforeAction)
                        LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)loverWeatherWebRoot.transform, action);
                    else
                        action();
                });
            BindRoomSubmenuPressSound(button);
            return button;
        }
        private void ShowLoverLocalWebTop()
        {
            CreateLoverWebPage("TOWANO.NET", localSite: true); UpdateLoverWebRead(null);
            var history = new LovePlusLocalWebReadState(persistentSession.ScenarioState);
            for (var page = 0; page < 4; page++)
            {
                var selected = page;
                var row = loverOriginalWeb.Picture("Local Web Category " + page, loverWebBody,
                    LoverWebPictures[page], new Vector2(0,72 - page * 42), new Vector2(218,32));
                LovePlusOriginalWebUi.Hit(row, () => LovePlusMenuSlide.Play<Button>(loverWebBody, () => OpenLoverWebCategory(selected)));
                if (history.IsNew(page) == true) loverOriginalWeb.Picture("NEW", row, "common_icon_new_RGBA4", new Vector2(82,0), new Vector2(31,14));
            }
            AddLoverWebReturn("返回", ShowLoverWebServices);
        }
        private void OpenLoverWebCategory(int page)
        {
            PlayUiSoundEffect(0x0100031au);
            ShowLoverWebCategory(page);
        }

        private void ShowLoverWebCategory(int page)
        {
            if (page == 2) ShowLoverWeatherWeb();
            else if (page == 3) ShowLoverWebFortune();
            else ShowLoverWebArticles(page, 0);
        }
        private void ShowLoverWebArticles(int category, int page)
        {
            CreateLoverWebPage(LoverWebTitles[category], category);
            try
            {
                var rows = category == 0 ? LovePlusLocalWebPages.News(LoverWebDate) : LovePlusLocalWebPages.Programmes(LoverWebDate);
                var available = Math.Max(160f, ((RectTransform)loverWeatherWebRoot.transform).rect.height - 80f);
                var viewport = CreateWebScroll("Local Web Articles", new Vector2(0, -10),
                    new Vector2(240, available), out var content);
                var rect = viewport.viewport;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(0, 30); rect.offsetMax = new Vector2(0, -40);
                content.sizeDelta = new Vector2(240, available);
                var offset = 4f;
                for (var index = 0; index < rows.Count; index++)
                    offset += CreateLoverWebArticle(content, rows[index], index, offset);
                content.sizeDelta = new Vector2(240, Math.Max(available, offset));
                viewport.verticalNormalizedPosition = 1;
                UpdateLoverWebRead(category);
            }
            catch (Exception error) { ShowLoverWebUnavailable(error); }
            AddLoverWebReturn("返回", ShowLoverLocalWebTop);
        }

        private float CreateLoverWebArticle(RectTransform parent, LovePlusLocalWebPages.Article row,
            int index, float offset)
        {
            // 2beeb8 consumes each raw row's kind/area/icon/HOT independently.
            // Original acts own panel type and divider/date colors, not the tab.
            var root = LovePlusOriginalWebUi.Rect("Local Web Article " + index, parent,
                new Vector2(0, -offset), new Vector2(240, 0));
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, 1f);
            var panel = loverOriginalWeb.Part("Pts_Spot_Pnl", root, new Vector2(0, -24));
            loverOriginalWeb.Play(panel, "Pts_Spot_Pnl_Tag_" + row.Kind.ToString("00"));
            var dateColor = loverOriginalWeb.Pane(panel, "Pic_Txt_Date").GetComponent<Image>().color;
            var title = loverOriginalWeb.TextInPane(panel, "Txt_Spot", row.Title(WebText),
                uiFont, 12, Color.black, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var date = loverOriginalWeb.TextInPane(panel, "Pic_Txt_Date",
                row.Month + "月" + row.Day + "日更新", uiFont, 10, dateColor, TextAnchor.MiddleRight);
            date.fontStyle = FontStyle.Bold;
            var area = loverOriginalWeb.Part("Pts_Spot_Area", root, new Vector2(22, -24));
            loverOriginalWeb.Play(area, "Pts_Spot_Area_Tag_" + row.Area.ToString("00"));
            // Place the rule-selected icon after the panel, preserving authored coordinates.
            loverOriginalWeb.Picture("Article Icon", root, "Web_Spot" + row.Icon.ToString("00"),
                new Vector2(-88, -24), new Vector2(40, 40));
            if (row.Hot)
            {
                var hot = loverOriginalWeb.Part("Pts_Spot_Hot", root, new Vector2(6, -36));
                loverOriginalWeb.Play(hot, "Pts_Spot_Hot_Tag_00");
            }
            // Text must be above the dotted divider's transparent field.
            title.transform.parent.SetAsLastSibling();
            date.transform.parent.SetAsLastSibling();
            var body = AddText("Article Body " + index, root, row.Body(WebText), 12, Color.black,
                new Vector2(0, -54), new Vector2(168, 84), TextAnchor.UpperLeft);
            body.rectTransform.pivot = new Vector2(.5f, 1f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.15f;
            var bodyHeight = Math.Max(56f, body.preferredHeight);
            body.rectTransform.sizeDelta = new Vector2(168, bodyHeight);
            // Keep the original four-line minimum and leave space below the measured text.
            return 54f + bodyHeight + 5f;
        }
        private ScrollRect CreateWebScroll(string name, Vector2 position, Vector2 size, out RectTransform content)
        {
            var viewport = LovePlusOriginalWebUi.Rect(name, loverWeatherWebRoot.transform, position, size);
            var image = viewport.gameObject.AddComponent<Image>(); image.color = new Color(1,1,1,.01f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            content = LovePlusOriginalWebUi.Rect("Content", viewport, Vector2.zero, size);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f,1);
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var bar = LovePlusOriginalWebUi.Rect("Scrollbar", loverWeatherWebRoot.transform, position + new Vector2(size.x/2-2,0), new Vector2(5,size.y));
            var background = bar.gameObject.AddComponent<Image>(); background.color = new Color(.8f,.8f,.75f,.6f);
            var handle = loverOriginalWeb.Picture("Handle", bar, "C_Bar02", Vector2.zero, new Vector2(5,40));
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>(); scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handle.GetComponent<Image>(); scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }
        private void AddLoverWebScrollableText(string name, string body, Vector2 position, Vector2 size)
        {
            var scroll = CreateWebScroll(name + " Viewport", position, size, out var content);
            var text = AddText(name, content, body, 13, Ink, Vector2.zero, new Vector2(size.x-12,size.y), TextAnchor.UpperLeft);
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            var height = Math.Max(size.y,text.preferredHeight+10);
            content.sizeDelta = new Vector2(size.x,height);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(.5f,1);
            text.rectTransform.pivot = new Vector2(.5f,1); text.rectTransform.sizeDelta = new Vector2(size.x-12,height);
            scroll.verticalNormalizedPosition = 1;
        }
        private void ShowLoverWebUnavailable(Exception error)
        {
            AddText("Unavailable",loverWeatherWebRoot.transform,"暂时无法读取这项资讯。",14,Ink,new Vector2(0,25),new Vector2(240,80),TextAnchor.MiddleCenter);
            Debug.LogWarning("Lover local Web unavailable: "+error.Message);
        }
    }
}
