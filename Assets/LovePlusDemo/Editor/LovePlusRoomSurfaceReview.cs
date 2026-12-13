using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Read-only art comparison plus shared-room/option geometry regression.</summary>
    public static class LovePlusRoomSurfaceReview
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly string Output = Path.GetFullPath("build/room-surfaces-20261119");
        private static Font font;
        public static void RunDialogAndReplayRegressionFromCommandLine()
        {
            var failures = new List<string>();
            try { VerifyDialogTypographyAndCover(); } catch (Exception error) { failures.Add("dialog: " + error.Message); }
            try { Debug.Log(LovePlus.Scenario.Editor.LoverDiaryReplayContextSmokeTest.RunNormalBankChecks()); }
            catch (Exception error) { failures.Add("replay: " + error.Message); }
            try { Debug.Log(LovePlus.Scenario.Editor.LoverDiaryReplayContextSmokeTest.RunNativeBadgeIndexChecks()); }
            catch (Exception error) { failures.Add("badge: " + error.Message); }
            try { Debug.Log(LovePlus.Scenario.Editor.LoverDiaryReplayContextSmokeTest.RunChecks()); }
            catch (Exception error) { failures.Add("native replay: " + error.Message); }
            try { LovePlusLoverDiaryPresentationSmokeTest.Run(); }
            catch (Exception error) { failures.Add("native badges: " + error.Message); }
            if (failures.Count > 0) throw new InvalidOperationException(string.Join("\n", failures));
            Debug.Log("LOVEPLUS_DIALOG_REPLAY_REGRESSION_OK");
        }

        public static void RunCalendarReplayFromCommandLine()
        {
            RunDialogAndReplayRegressionFromCommandLine();
            LovePlusLoverHomeUiSmokeTest.RunOrdinaryArchiveReplayHomeFromCommandLine();
        }

        public static void RunSharedDialogContractsFromCommandLine()
        {
            typeof(LovePlusMyroomUiSmokeTest).GetMethod("VerifySaveDialog", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            typeof(LovePlusGameSettingsSmokeTest).GetMethod("RunAll", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            Debug.Log(LovePlus.Scenario.Editor.LoverEventReplaySmokeTest.RunChecks());
            RunDialogAndReplayRegressionFromCommandLine();
            Debug.Log("LOVEPLUS_SHARED_DIALOG_CONTRACTS_OK");
        }

        private static void VerifyDialogTypographyAndCover()
        {
            var root = new GameObject("Dialog regression canvas", typeof(RectTransform), typeof(Canvas));
            var holder = new GameObject("Dialog owner");
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var area = (RectTransform)root.transform; area.sizeDelta = new Vector2(240, 530);
                root.AddComponent<Image>().color = new Color32(168, 195, 194, 255);
                var header = Rect(root.transform, "Independent header", new Vector2(0, 254), new Vector2(240, 22));
                header.gameObject.AddComponent<Image>().color = Color.white;
                var heading = Rect(header, "Header title", Vector2.zero, new Vector2(220, 22)).gameObject.AddComponent<Text>();
                LovePlusFonts.Bind(heading, LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                heading.text = "时间设置"; heading.fontSize = 14; heading.alignment = TextAnchor.MiddleCenter; heading.color = Color.black;
                var page = Rect(root.transform, "Page under header", Vector2.zero, Vector2.zero);
                page.anchorMin = Vector2.zero; page.anchorMax = Vector2.one;
                page.offsetMin = Vector2.zero; page.offsetMax = new Vector2(0, -22);
                var dialog = holder.AddComponent<LovePlusMyroomSaveDialog>();
                dialog.Initialize(page, LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), () => false, null, null);
                int RenderedPointSize()
                {
                    Canvas.ForceUpdateCanvases();
                    var label = root.GetComponentsInChildren<Text>().Single(text => text.name == "Myroom Save Message");
                    label.cachedTextGenerator.Populate(label.text, label.GetGenerationSettings(label.rectTransform.rect.size));
                    return label.resizeTextForBestFit ? label.cachedTextGenerator.fontSizeUsedForBestFit : label.fontSize;
                }
                dialog.ShowDecision("切换到跳过模式吗？", null);
                var shortSize = RenderedPointSize();
                var output = Path.GetFullPath("build/room-calendar-dialog-20261119"); Directory.CreateDirectory(output);
                root.transform.localScale = Vector3.one * 3;
                Capture(root, Path.Combine(output, "dialog-confirmation.png"), 720, 1590);
                dialog.HideImmediately();
                dialog.ShowMessage("可查看游戏中的时间，或与手机系统时间同步。\n\n更改时间前，请仔细阅读注意事项。");
                var longSize = RenderedPointSize();
                var blocker = root.GetComponentsInChildren<Image>().Single(image => image.name == "Myroom Save Dialog");
                var corners = new Vector3[4]; blocker.rectTransform.GetWorldCorners(corners);
                var points = corners.Select(point => (Vector2)area.InverseTransformPoint(point)).ToArray();
                var covers = points.Min(point => point.x) <= area.rect.xMin && points.Max(point => point.x) >= area.rect.xMax &&
                    points.Min(point => point.y) <= area.rect.yMin && points.Max(point => point.y) >= area.rect.yMax;
                Debug.Log($"LOVEPLUS_DIALOG_REPRO: short={shortSize} long={longSize} fullCanvas={covers}");
                Need(shortSize == 14 && longSize == 14 && covers, "Expected both bodies at 14 points and a full-canvas modal mask.");
                Capture(root, Path.Combine(output, "dialog-long-notice.png"), 720, 1590);
                dialog.HideImmediately();
                dialog.ShowMessage(string.Concat(Enumerable.Repeat("可查看游戏中的时间，或与手机系统时间同步。\n", 20)));
                var body = root.GetComponentsInChildren<Text>().Single(text => text.name == "Myroom Save Message");
                var scroll = body.GetComponentInParent<ScrollRect>();
                Need(!body.resizeTextForBestFit && body.fontSize == 14 && scroll.vertical &&
                    body.rectTransform.rect.height >= body.preferredHeight - .1f,
                    "Long dialog shrank or lost its overflow text instead of scrolling.");
                // This synchronous test runs outside Play mode: invoke the
                // lifecycle explicitly (Unity does not awaken this owner).
                holder.SendMessage("OnDestroy");
                UnityEngine.Object.DestroyImmediate(holder);
                Need(root.GetComponentsInChildren<LovePlusInformationDialog>(true).Length == 0,
                    "Retired page left an orphan full-screen dialog behind.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(root); }
        }
        public static void RunFromCommandLine()
        {
            Directory.CreateDirectory(Output);
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
            LovePlusCommunicationIconPreflight.Validate();
            LovePlusRoomFollowupSmokeTest.Run();
            VerifyRoomCover();
            VerifyClassroomBackground();
            VerifyPatternedOption();
            RenderPatternedDocumentation();
            Compare("mail-icons", "邮件菜单图标：原图与当前高清映射", new[]
            {
                ("收件箱", "LovePlusDemo/UI/Mail/mail_icon_jyusin_RGBA4"),
                ("写邮件", "LovePlusDemo/UI/Mail/mail_icon_shinki_RGBA4"),
                ("铃声设定", "LovePlusDemo/UI/Mail/mail_icon_chak_RGBA4")
            });
            Compare("telephone-icons", "电话菜单图标：原图与当前高清映射", new[]
            {
                ("来电记录", "LovePlusDemo/UI/Telephone/Sel_Icon_te01"),
                ("约会预定", "LovePlusDemo/UI/Telephone/Sel_Icon_te02"),
                ("额外的约会", "LovePlusDemo/UI/Telephone/Sel_Icon_te03"),
                ("约她出来", "LovePlusDemo/UI/Telephone/Sel_Icon_te04"),
                ("取消约会", "LovePlusDemo/UI/Telephone/Sel_Icon_te06"),
                ("更改约会", "LovePlusDemo/UI/Telephone/Sel_Icon_te07"),
                ("更改旅行", "LovePlusDemo/UI/Telephone/Sel_Icon_te08")
            });
            LovePlusMailComposePresentationSmokeTest.RunFromCommandLine();
            LovePlusMailRingtonePresentationSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_ROOM_SURFACE_REVIEW_OK: " + Output);
        }
        private static void VerifyRoomCover()
        {
            var holder = new GameObject("Cover fixture"); holder.SetActive(false);
            var root = new GameObject("Cover canvas", typeof(RectTransform), typeof(Canvas));
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                var area = (RectTransform)root.transform;
                var safe = Rect(root.transform, "Inset safe area", Vector2.zero, new Vector2(210, 450));
                Set(host, "canvas", canvas); Set(host, "safeAreaRoot", safe); Set(host, "uiFont", font);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(Output, "cover-save")));
                persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
                Set(host, "persistentSession", persistent);
                var settings = new LovePlusGameSettingsState(); Set(host, "gameSettings", settings);
                foreach (var hd in new[] { false, true })
                {
                    settings.UseHighDefinitionBackgrounds = hd;
                    Call(host, "EnsureLoverRoomShell", new object[] { null });
                    var image = Get<Image>(host, "loverRoomBackdrop");
                    var clip = (RectTransform)image.transform.parent;
                    foreach (var size in new[] { new Vector2(240, 320), new Vector2(240, 426), new Vector2(240, 530),
                        new Vector2(240, 650), new Vector2(480, 320) })
                    {
                        area.sizeDelta = size;
                        Canvas.ForceUpdateCanvases();
                        // No room-refresh call after changing viewport dimensions.
                        Cover(image, clip, area);
                        var position = image.rectTransform.anchoredPosition;
                        var extent = image.rectTransform.sizeDelta;
                        foreach (var title in new[] { "日程", "邮件", "电话", "日历", "WEB", "地图", "我的数据", "物品列表", null })
                        {
                            Call(host, "SetLoverRoomPageTitle", new object[] { title });
                            Canvas.ForceUpdateCanvases();
                            Cover(image, clip, area);
                            Need(image.rectTransform.anchoredPosition == position && image.rectTransform.sizeDelta == extent,
                                "Header show/hide recrops the room.");
                            if (title == "日程" || title == "邮件" || title == "电话" || title == "地图" ||
                                title == "WEB" || title == "我的数据" || title == "物品列表")
                            {
                                var text = Get<Text>(host, "loverRoomPageCaption");
                                var expected = title.Length == 2 ? title[0] + " " + title[1] : title;
                                Need(text.gameObject.activeInHierarchy && text.text == expected &&
                                    !Get<Image>(host, "loverRoomPageTitle").gameObject.activeSelf &&
                                    Mathf.Abs(area.InverseTransformPoint(text.rectTransform.position).x) < .01f,
                                    "Shared page title is not screen-centered live text with one space.");
                            }
                        }
                    }
                }
            }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(holder); }
            Debug.Log("LOVEPLUS_ROOM_COVER_OK: five sizes, native/HD, resize without refresh, eight header states");
        }

        private static void RenderPatternedDocumentation()
        {
            var root = new GameObject("Patterned option documentation", typeof(RectTransform), typeof(Canvas));
            var events = new GameObject("Documentation events", typeof(EventSystem));
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                root.GetComponent<Canvas>().scaleFactor = 3;
                ((RectTransform)root.transform).sizeDelta = new Vector2(280,220);
                root.transform.localScale = Vector3.one * 3;
                Label(root.transform,"普通状态",new Vector2(0,84),13);
                LovePlusOptionMenuItem.CreatePatterned(root.transform,font,"Normal","女友的邮件",new Vector2(0,53),null);
                Label(root.transform,"按压状态 · 命中区不移动",new Vector2(0,-12),13);
                var pressed = LovePlusOptionMenuItem.CreatePatterned(root.transform,font,"Pressed","女友的邮件",new Vector2(0,-45),null);
                pressed.OnPointerDown(new PointerEventData(events.GetComponent<EventSystem>()){button=PointerEventData.InputButton.Left});
                Capture(root,Path.GetFullPath("docs/assets/ui-components/patterned-option-menu.png"),840,660);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(events); }
        }

        public static void RunTelephonePressFromCommandLine()
        {
            Directory.CreateDirectory(Output);
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
            var root = new GameObject("Telephone press fixture", typeof(RectTransform), typeof(Canvas));
            var events = new GameObject("Telephone events", typeof(EventSystem));
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                root.GetComponent<Canvas>().scaleFactor = 3;
                ((RectTransform)root.transform).sizeDelta = new Vector2(280, 220);
                root.transform.localScale = Vector3.one * 3;
                var item = LovePlusIconMenuItem.CreateTelephone(root.transform, font, "Telephone", "收件箱",
                    LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Mail/mail_icon_jyusin_RGBA4"), Vector2.zero, null);
                item.SetIconScale(.85f); item.Label.fontSize = item.Label.resizeTextMaxSize = 14;
                var rect = (RectTransform)item.transform;
                var visual = (RectTransform)rect.Find("Icon Menu Visual");
                var pointer = new PointerEventData(events.GetComponent<EventSystem>()) { button = PointerEventData.InputButton.Left };
                Capture(root, Path.Combine(Output, "telephone-rest.png"), 840, 660);
                item.OnPointerDown(pointer);
                Need(rect.anchoredPosition == Vector2.zero && visual.anchoredPosition == new Vector2(2, -2),
                    "Telephone must shift only its visual down and right.");
                Capture(root, Path.Combine(Output, "telephone-pressed.png"), 840, 660);
                item.OnPointerUp(pointer);
                Need(visual.anchoredPosition == Vector2.zero, "Telephone must reset after release.");
                Debug.Log("LOVEPLUS_TELEPHONE_PRESS_VISUAL_OK: down/right, fixed hit, restore, two captures");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(events); }
        }

        private static void VerifyClassroomBackground()
        {
            var holder=new GameObject("Classroom background fixture");holder.SetActive(false);
            var root=new GameObject("Classroom canvas",typeof(RectTransform),typeof(Canvas));
            try
            {
                var host=holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                var area=(RectTransform)root.transform;area.sizeDelta=new Vector2(240,530);
                var safe=Rect(root.transform,"Safe area",Vector2.zero,area.sizeDelta);
                Set(host,"canvas",canvas);Set(host,"safeAreaRoot",safe);Set(host,"uiFont",font);
                var session=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(Output,"classroom-save")));
                session.StartNewGame();session.Progression.OpeningProfile.SetRoomStyle(1);
                session.StoryMode.BeginOpening();session.StoryMode.CompleteOpening();session.Progression.FriendMode.Complete(0);
                session.Progression.LoverMode.CompleteConfession(0,session.Progression.Relationship(0),session.Progression.Calendar.OriginalDate);
                session.StoryMode.CompleteFriendMode();
                var story=new LovePlusStoryModeSession(session.Progression,session.ScenarioState,session.StoryMode,LovePlusStoryModeDemoContent.Create());
                var time=new DateTime(2026,11,19,13,36,0);story.InitializeLoverHome(observedTime:time);
                var planning=new LovePlusLoverSchedulePlanningSession(session.Progression,session.ScenarioState,story.LoverCurrentDay,(state,plan)=>
                {
                    var rows=new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                    for(var i=0;i<4;i++)rows[i]=new[]{new LovePlusLoverScheduleCandidate(7)};
                    return rows;
                });
                Need(planning.TryCommit(null,null,out _),"Classroom fixture plan failed.");
                Set(host,"persistentSession",session);Set(host,"storyModeSession",story);
                Set(host,"loverEditorClock",(Func<DateTime>)(()=>time));
                Set(host,"backgroundPreparation",System.Threading.Tasks.Task.FromResult(LovePlusBackgroundDocument.FromJson(
                    LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text)));
                Set(host,"gameSettings",new LovePlusGameSettingsState());
                Call(host,"EnsureLoverRoomShell",new object[]{null});
                var image=Get<Image>(host,"loverRoomBackdrop");
                Need(Get<uint>(host,"loverHomeBackgroundSelector")==142 && image.sprite!=null &&
                    image.sprite.name.StartsWith("bs_"),"Home still uses the static room for native classroom category7.");
                var original=image.sprite;
                foreach(var title in new[]{"日程","邮件","电话",null})
                {
                    Call(host,"SetLoverRoomPageTitle",new object[]{title});
                    Need(image.sprite==original,"Classroom changed with subpage title.");
                }
                Debug.Log("LOVEPLUS_HOME_CLASSROOM_OK: category7 selector142 resource="+image.sprite.name);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(holder);}
        }
        private static void Cover(Image image, RectTransform clip, RectTransform viewport)
        {
            Need(image.sprite != null && clip.offsetMin == Vector2.zero && clip.offsetMax == Vector2.zero,
                "Room does not use a full-viewport clipping rectangle.");
            var corners = new Vector3[4]; image.rectTransform.GetWorldCorners(corners);
            var points = corners.Select(point => (Vector2)viewport.InverseTransformPoint(point)).ToArray();
            Need(points.Min(point => point.x) <= viewport.rect.xMin && points.Max(point => point.x) >= viewport.rect.xMax &&
                points.Min(point => point.y) <= viewport.rect.yMin && points.Max(point => point.y) >= viewport.rect.yMax,
                "Room leaves a gap on one or more screen edges after resizing.");
            var source = image.sprite.rect.size; var rect = image.rectTransform.rect.size;
            Need(Mathf.Abs(rect.x / source.x / (rect.y / source.y) - 1) < .0001f, "Room sprite is stretched.");
        }
        private static void VerifyPatternedOption()
        {
            var root = new GameObject("Pattern option fixture", typeof(RectTransform), typeof(Canvas));
            var events = new GameObject("Pattern events", typeof(EventSystem));
            try
            {
                var item = LovePlusOptionMenuItem.CreatePatterned(root.transform, font, "Patterned item", "女友的邮件", Vector2.zero, () => { });
                var rect = (RectTransform)item.transform; var before = rect.anchoredPosition;
                var visual = (RectTransform)rect.Find("Option Menu Visual");
                var pattern = item.GetComponentsInChildren<RawImage>().Single(image => image.name == "Interior Pattern");
                Need(pattern.texture.name == "Quest_Btn01_base" && pattern.uvRect.xMin >= 10f / 218 &&
                    pattern.uvRect.xMax <= 208f / 218 + .0001f && pattern.uvRect.yMin >= 11f / 44,
                    "Option includes the old texture border/shadow instead of only its interior.");
                var pointer = new PointerEventData(events.GetComponent<EventSystem>()) { button = PointerEventData.InputButton.Left };
                item.OnPointerDown(pointer);
                Need(rect.anchoredPosition == before && visual.anchoredPosition == new Vector2(2, -2),
                    "Patterned option press changed hit geometry or bypassed common feedback.");
                item.OnPointerUp(pointer);
                Need(visual.anchoredPosition == Vector2.zero, "Patterned option did not restore on release.");
                item.interactable = false;
                Need(Mathf.Abs(pattern.color.a - .55f) < .001f, "Disabled pattern does not follow the frame opacity.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(events); }
            Debug.Log("LOVEPLUS_PATTERNED_OPTION_OK: interior crop, shared press/release/disable, fixed hit box");
        }
        private static void Compare(string file, string title, (string label, string resource)[] rows)
        {
            var height = rows.Length * 180 + 140;
            var root = new GameObject(title, typeof(RectTransform), typeof(Canvas));
            var old = LovePlusHighDefinitionUi.Enabled;
            var filters = new Dictionary<Texture, FilterMode>();
            var metadata = new List<object>();
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta = new Vector2(1200, height);
                Label(root.transform, title, new Vector2(0, height / 2f - 36), 28);
                Label(root.transform, "原图（可见区域放大）", new Vector2(-250, height / 2f - 83), 21);
                Label(root.transform, "当前高清映射", new Vector2(300, height / 2f - 83), 21);
                LovePlusHighDefinitionUi.SetEnabled(true);
                for (var i = 0; i < rows.Length; i++)
                {
                    var row = rows[i]; var y = height / 2f - 220 - i * 180;
                    var original = LovePlusResources.Load<Texture2D>(row.resource);
                    Need(original != null, "Original icon unavailable: " + row.resource);
                    var mapping = LovePlusHighDefinitionUi.Resolve(original);
                    var source = mapping == null ? new Rect(0, 0, 1, 1) : Bounds(mapping.sourceBounds);
                    var target = mapping == null ? source : Bounds(mapping.targetBounds);
                    filters[original] = original.filterMode; original.filterMode = FilterMode.Point;
                    Label(root.transform, row.label, new Vector2(-480, y), 23);
                    Icon(root.transform, original, source, new Vector2(-250, y));
                    Icon(root.transform, mapping?.Texture ?? original, target, new Vector2(300, y));
                    Label(root.transform, original.width + " × " + original.height, new Vector2(-250, y - 65), 18);
                    Label(root.transform, mapping == null ? "暂无独立高清稿，当前沿用原图" :
                        mapping.Texture.width + " × " + mapping.Texture.height, new Vector2(300, y - 65), 18);
                    metadata.Add(new { row.label, row.resource, originalSize = new[] { original.width, original.height },
                        highDefinition = mapping?.highDefinition,
                        source = new[] { source.x, source.y, source.width, source.height },
                        target = new[] { target.x, target.y, target.width, target.height } });
                }
                Capture(root, Path.Combine(Output, file + ".png"), 1200, height);
                File.WriteAllText(Path.Combine(Output, file + ".json"), JsonConvert.SerializeObject(metadata, Formatting.Indented));
            }
            finally
            {
                foreach (var pair in filters) pair.Key.filterMode = pair.Value;
                LovePlusHighDefinitionUi.SetEnabled(old); UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static Rect Bounds(LovePlusHighDefinitionUi.UvBounds value) => new Rect(value.x, value.y, value.width, value.height);
        private static void Icon(Transform parent, Texture texture, Rect uv, Vector2 at)
        {
            var size = new Vector2(texture.width * uv.width, texture.height * uv.height);
            var image = Rect(parent, "Artwork", at, size * (112 / Mathf.Max(size.x, size.y))).gameObject.AddComponent<RawImage>();
            image.texture = texture; image.uvRect = uv; image.raycastTarget = false;
        }
        private static void Label(Transform parent, string text, Vector2 at, int size)
        {
            var label = Rect(parent, text, at, new Vector2(490, 44)).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(label, font); label.text = text; label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter; label.verticalOverflow = VerticalWrapMode.Overflow;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.color = new Color32(48, 60, 65, 255); label.raycastTarget = false;
        }
        private static RectTransform Rect(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = at; rect.sizeDelta = size; return rect;
        }
        private static void Capture(GameObject root, string path, int width, int height)
        {
            var cameraRoot = new GameObject("Art comparison camera", typeof(Camera));
            var camera = cameraRoot.GetComponent<Camera>();
            var target = new RenderTexture(width, height, 24);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 29;
                camera.orthographic = true; camera.orthographicSize = height / 2f;
                camera.transform.position = new Vector3(0, 0, -10); camera.cullingMask = 1 << 29;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(225, 232, 234, 255);
                camera.targetTexture = target; root.GetComponent<Canvas>().worldCamera = camera;
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply(); File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(cameraRoot);
            }
        }
        private static void Set(object host, string field, object value) => host.GetType().GetField(field, Private).SetValue(host, value);
        private static T Get<T>(object host, string field) => (T)host.GetType().GetField(field, Private).GetValue(host);
        private static void Call(object host, string method, params object[] args) => host.GetType().GetMethod(method, Private).Invoke(host, args);
        private static void Need(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    }
}
