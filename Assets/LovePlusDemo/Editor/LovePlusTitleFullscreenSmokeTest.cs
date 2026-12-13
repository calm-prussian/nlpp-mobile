using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Original-art examples of the merged Title and real TitleGirl.</summary>
    public static class LovePlusTitleFullscreenSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int[] Variants = { 7, 5, 11 };
        private static DateTime[] Dates =
        {
            new DateTime(2026, 5, 18, 12, 0, 0),
            new DateTime(2026, 1, 3, 12, 0, 0),
            new DateTime(2026, 12, 22, 12, 0, 0)
        };
        private static Vector2Int[] Sizes =
        {
            new Vector2Int(720, 1280), new Vector2Int(720, 1600), new Vector2Int(768, 1024)
        };
        private static readonly List<object> Samples = new List<object>();
        private static LovePlusDemoBootstrap host;
        private static string output, failure, previousSaveRoot;
        private static bool stopping, previousStartup, previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static double deadline;
        private static int context, stage;
        private static DateTime fixtureClock;
        private static bool finishMatrix;
        private static bool feedbackReview;
        private static Sprite[] finishDerivedSprites;
        private static Text[] footerCaptions;
        private static Font[] footerFonts;

        public static void RunFeedbackFromCommandLine()
        {
            feedbackReview = true;
            Variants = new[] { 0 };
            Dates = new[] { new DateTime(2026, 11, 17, 12, 0, 0) };
            RunFromCommandLine();
        }

        public static void RunSpacingFromCommandLine()
        {
            try { LovePlusTitleNativeUiSmokeTest.Run(); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); return; }
            feedbackReview = true;
            Variants = new[] { 7 };
            Dates = new[] { new DateTime(2026, 5, 18, 12, 0, 0) };
            Sizes = new[] { new Vector2Int(720, 1280), new Vector2Int(720, 1600),
                new Vector2Int(1216, 2688), new Vector2Int(768, 1024) };
            RunFromCommandLine();
        }

        public static void RunFinishFromCommandLine()
        {
            finishMatrix = true;
            Variants = new[] { 0, 2, 5, 7, 9, 10, 11, 12 };
            Dates = new[] { new DateTime(2026, 5, 18), new DateTime(2026, 7, 25),
                new DateTime(2026, 1, 3), new DateTime(2026, 5, 18), new DateTime(2026, 6, 15),
                new DateTime(2026, 10, 26), new DateTime(2026, 12, 22), new DateTime(2026, 2, 10) };
            Sizes = new[] { new Vector2Int(720, 1280), new Vector2Int(1080, 1920),
                new Vector2Int(1080, 2340), new Vector2Int(1080, 2400), new Vector2Int(1080, 2520),
                new Vector2Int(1536, 2048), new Vector2Int(1080, 1080), new Vector2Int(2208, 1840) };
            RunGeometry();
            RunFromCommandLine();
        }

        public static void RunGeometryFromCommandLine()
        {
            try
            {
                RunGeometry();
                Debug.Log("LOVEPLUS_TITLE_FULLSCREEN_GEOMETRY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_TITLE_FULLSCREEN_GEOMETRY_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunGeometry()
        {
            var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
            var holder = new GameObject("Fullscreen Title geometry fixture");
            holder.SetActive(false);
            var bootstrap = holder.AddComponent<LovePlusDemoBootstrap>();
            var controller = holder.AddComponent<LovePlusTitlePresentationController>();
            var flow = Get<LovePlusTitleNativeFlow>(controller, "flow");
            var viewportObject = new GameObject("Merged viewport", typeof(RectTransform));
            var viewport = viewportObject.GetComponent<RectTransform>();
            var extensionObject = new GameObject("Extension", typeof(RectTransform));
            extensionObject.transform.SetParent(viewport, false);
            var extensionRect = extensionObject.GetComponent<RectTransform>();
            extensionRect.anchorMin = Vector2.zero; extensionRect.anchorMax = Vector2.one;
            extensionRect.sizeDelta = Vector2.zero;
            var extension = extensionObject.AddComponent<LovePlusTitleBackgroundExtension>();
            extension.Initialize(viewport, controller, pack.state_a.native_height);
            try
            {
                viewport.sizeDelta = new Vector2(240, 320);
                var create = typeof(LovePlusDemoBootstrap).GetMethod("CreateOriginalTitleComponent", Private);
                var band = (LovePlusBclanPanePlayer)create.Invoke(bootstrap, new object[]
                    { pack.common_background.vertical_line, viewport, "LovePlusDemo/UI/Title/Backgrounds/Common/" });
                var bandRoot = (RectTransform)viewport.Find("Native Title vertical-line");
                typeof(LovePlusDemoBootstrap).GetMethod("SetTitleBandOffset", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { bandRoot });
                band.Play(pack.common_background.vertical_line.Act(3), true);
                var bandPane = bandRoot.GetComponentsInChildren<RectTransform>(true)
                    .Single(rect => rect.name == "Pic_Tit_back_WLv");
                var corners = new Vector3[4];
                foreach (var frame in new[] { 0f, 30f, 69f })
                {
                    typeof(LovePlusBclanPanePlayer).GetMethod("Sample", Private).Invoke(band, new object[] { frame });
                    bandPane.GetWorldCorners(corners);
                    var bottom = corners.Min(point => viewport.InverseTransformPoint(point).y);
                    Require(bottom <= -4.99f, "The white Title band leaves the gray/blue seam exposed: bottom=" + bottom);
                }
                UnityEngine.Object.DestroyImmediate(bandRoot.gameObject);
                var build = typeof(LovePlusDemoBootstrap).GetMethod(
                    "CreateOriginalTitleBackgroundVariantVisual", Private);
                foreach (var variant in Variants)
                {
                    var asset = pack.backgrounds.Single(value => value.variant == variant);
                    var arguments = new object[] { asset, viewport, "BG" + variant, null };
                    build.Invoke(bootstrap, arguments);
                    var nativeRoot = (GameObject)arguments[3];
                    extension.RegisterTheme(asset, nativeRoot);
                    flow.Enter(Dates[Array.IndexOf(Variants, variant)], false, variant);
                    var animated = new HashSet<string>(asset.animation.sections.pai1.entries.Select(entry => entry.name));
                    var before = nativeRoot.GetComponentsInChildren<RectTransform>(true)
                        .Where(rect => animated.Contains(rect.name)).ToDictionary(rect => rect, rect => rect.localPosition);
                    foreach (var size in new[] { new Vector2(240, 320), new Vector2(240, 426.6667f),
                                 new Vector2(240, 533.3333f), new Vector2(240, 1800), new Vector2(480, 320) })
                    {
                        viewport.sizeDelta = size;
                        viewport.ForceUpdateRectTransforms();
                        extension.RefreshNow();
                        Require(extension.ActiveVariant == variant, "Extension selected another theme.");
                        Require(Mathf.Abs(extension.BackdropArea - size.x * size.y) < size.x,
                            "Backdrop panels leave a hole or overlap at " + size);
                        Require(extension.ActiveTileCount > 0, "Original mesh sprite is missing for BG" + variant);
                        if (size.y == 1800) Require(extension.ActiveTileCount > 5,
                            "Tall display still uses a fixed five-tile mesh.");
                        foreach (var pair in before)
                            Require(pair.Key.localPosition == pair.Value,
                                "Fullscreen adaptation changed an original animated transform: " + pair.Key.name);
                    }
                    UnityEngine.Object.DestroyImmediate(nativeRoot);
                }
            }
            finally
            {
                if (!Application.isPlaying)
                    typeof(LovePlusTitleBackgroundExtension).GetMethod("OnDestroy", Private).Invoke(extension, null);
                UnityEngine.Object.DestroyImmediate(viewportObject);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_FULLSCREEN_OUTPUT") ??
                Path.Combine("build/title-fullscreen-smoke", DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            Directory.CreateDirectory(output);
            previousSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            Samples.Clear(); context = stage = 0; host = null; failure = null; stopping = false;
            Application.logMessageReceived += OnLog;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.isPlaying = true;
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception && failure == null) failure = message + "\n" + stack;
        }

        private static void OnState(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 1200;
                EditorApplication.update += Tick;
            }
            if (change != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= OnState;
            Application.logMessageReceived -= OnLog;
            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.AllowAutoRefresh();
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousSaveRoot);
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
            EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
            EditorSettings.enterPlayModeOptions = previousOptions;
            if (finishMatrix && finishDerivedSprites != null && finishDerivedSprites.Any(sprite => sprite != null))
                failure = failure ?? "Automatic Title owner destruction retained derived BG00 sprites.";
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, samples = Samples,
                scope = feedbackReview ? $"Title caption/white-strip feedback: one formal BG{Variants[0]:00}/girl0 path, {Sizes.Length} viewport sizes, live glyph geometry/white outlines, 21 portrait Touch-exit frames and actual menu transition. QA save/clock; no phone, complete natural eligibility or performance claim." :
                    finishMatrix ? "Eight real date/relationship-selected backgrounds, three heroines and eight viewport sizes (including square/fold). Formal ShowTitle/VM/voice/model path. QA initial profile/relationship/clock; background and girl only. Existing menu unchanged; no phone, natural rare unlock or complete natural greeting eligibility claim." :
                    "Original-art merged phone Title: three themes naturally selected by explicit QA dates, three heroines, three screen ratios and four sampled original frames. Initial relationship/profile/clock and a fresh Title visit per case are QA inputs. Actual ShowTitle, VM, voice, outfits and portrait RT; no phone, natural unlock or HD claim."
            }, Formatting.Indented));
            Debug.Log((failure == null ? "LOVEPLUS_TITLE_FULLSCREEN_OK: " : "LOVEPLUS_TITLE_FULLSCREEN_FAILED: " + failure) + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                Require(EditorApplication.timeSinceStartup < deadline, "Fullscreen QA timed out at case " + context);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
                if (Get<bool>(host, "titleLoading") || Get<bool>(host, "titleLoverAppearanceLoading")) return;
                if (stage == 2)
                {
                    if (!title.OriginalMenuReady) return;
                    var menuFooter = Get<GameObject>(host, "titleRoot").GetComponentsInChildren<Text>()
                        .Where(text => text.name == "Application Version" || text.name == "Copyright Text").ToArray();
                    if (feedbackReview)
                    {
                        Require(menuFooter.SequenceEqual(footerCaptions) &&
                                menuFooter.Select(text => text.font).SequenceEqual(footerFonts),
                            "Title footer replaced its text or font during the menu transition.");
                        Samples.Add(new { footerPhase = "menu", fonts = menuFooter.Select(text => new {
                            text.name, font = text.font.name, fontId = text.font.GetInstanceID(),
                            textId = text.GetInstanceID(), text.fontSize,
                            outlinePixels = text.GetComponent<LovePlusTitleCaptionOutline>().PixelWidth }).ToArray() });
                    }
                    Require(!Get<LovePlusTitleGirlPlayback>(host, "titleGirlPlayback").Active &&
                        !Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession").IsActive,
                        "The real lover TitleGirl survived its natural menu transition.");
                    foreach (var size in Sizes)
                        LovePlusScenarioCapture.Capture(host, output, $"native-menu-{size.x}x{size.y}", size.x, size.y,
                            verify: RefreshCaptionOutlines);
                    Stop(null);
                    return;
                }
                if (stage == 0)
                {
                    if (title.Phase != LovePlusTitlePhase.TouchStart ||
                        Get<LovePlusStartupSequenceController>(host, "startupSequence")?.IsLoading == true) return;
                    Require(title.UsesOriginalUiTransitions, "The active Title pack has no original UI acts.");
                    if (finishMatrix)
                        finishDerivedSprites = Get<List<Sprite>>(Get<LovePlusTitleBackgroundExtension>(host, "titleBackgroundExtension"), "derivedSprites").ToArray();
                    var roots = Get<Dictionary<int, GameObject>>(host, "titleBackgroundRoots");
                    foreach (var root in roots.Values)
                    foreach (var image in root.GetComponentsInChildren<LovePlusVertexColorImage>(true))
                        Require(image.sprite != null, "Original Title pane has no sprite: " + image.name);
                    PrepareFixture();
                    stage = 1;
                    return;
                }
                var playback = Get<LovePlusTitleGirlPlayback>(host, "titleGirlPlayback");
                Require(playback == null || playback.Failure == null, "Actual TitleGirl failed: " + playback?.Failure);
                if (playback == null || !playback.GreetingComplete || title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                var actor = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
                if (Variants[context / 3] != 0)
                    Require(actor != null && actor.IsActive && !actor.IsAppearanceLoading &&
                        actor.ActiveFashionComponentIds.Count > 0, "Actual TitleGirl outfit was replaced by a fallback.");
                Require(title.BackgroundVariant == Variants[context / 3], "Formal date selection chose another background.");
                if (feedbackReview)
                {
                    CaptureFeedback();
                    stage = 2;
                    return;
                }
                CaptureCase();
                context++;
                if (context == Variants.Length * 3)
                {
                    if (finishMatrix) { title.Hide(); Stop(null); return; }
                    title.OnTouchStart();
                    stage = 2;
                    return;
                }
                PrepareFixture();
            }
            catch (Exception exception) { Stop(exception.ToString()); }
        }

        private static void PrepareFixture()
        {
            var girl = context % 3;
            fixtureClock = Dates[context / 3].AddHours(finishMatrix ? 12 : 0);
            var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
            title.Hide();
            Set(host, "loverEditorClock", (Func<DateTime>)(() => fixtureClock));
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var process = (ScenarioRandomStream)typeof(LovePlusDemoBootstrap).GetProperty(
                "ProcessRandom", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var session = new LovePlusPersistentSession(store, "title-case-" + context, () => fixtureClock, process);
            var profile = new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 3, 2);
            var anchor = new DateTime(2024, 1, 8);
            session.StartNewGame(profile, fixtureClock);
            session.Progression.OpeningProfile.SetCharacter(girl);
            session.Progression.OpeningProfile.SetRoomStyle(1);
            session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
            session.Progression.Relationship((uint)girl).SetCharacterType(0);
            if (Variants[context / 3] != 0)
            {
                if (finishMatrix && LovePlusTitleBackgroundRules.Select(fixtureClock, profile, anchor, girl) != Variants[context / 3])
                    fixtureClock = Enumerable.Range(0, 365).Select(day => new DateTime(2026, 1, 1, 12, 0, 0).AddDays(day))
                        .First(date => LovePlusTitleBackgroundRules.Select(date, profile, anchor, girl) == Variants[context / 3]);
                session.Progression.FriendMode.Complete(girl);
                session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(anchor.Year, anchor.Month, anchor.Day, LovePlusOriginalCalendarDateSeed.Id));
                session.StoryMode.CompleteFriendMode();
                LovePlusLoverActivityStatistics.InitializeNewRelationship(session.ScenarioState);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(session.ScenarioState, girl);
                var scheduler = new LovePlusStoryModeSession(session.Progression, session.ScenarioState,
                    session.StoryMode, LovePlusStoryModeDemoContent.Create());
                scheduler.InitializeLoverHome(observedTime: fixtureClock);
            }
            var document = session.Save();
            if (Variants[context / 3] != 0)
                document.progression.profile_confession_date = anchor.ToString("O", CultureInfo.InvariantCulture);
            store.Save(session.SlotName, document);
            Require(session.TryLoad(), "Fullscreen QA source save did not restore.");
            Set(host, "persistentSession", session);
            Call("RecreateStoryModeSession");
            //Each independently initialized case represents a first app visit.
            //It keeps the actual process RNG and normal unprepared ShowTitle path.
            Set(title, "<VisitCount>k__BackingField", 0);
            // Each matrix case explicitly models a new cold-start composition.
            // Normal ShowTitle now resumes the menu after the first visit.
            typeof(LovePlusDemoBootstrap).GetMethod("ShowTitleImmediate", Private)
                .Invoke(host, new object[] { null, null });
        }

        private static void CaptureCase()
        {
            var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
            var playback = Get<LovePlusTitleGirlPlayback>(host, "titleGirlPlayback");
            var extension = Get<LovePlusTitleBackgroundExtension>(host, "titleBackgroundExtension");
            Require(extension != null, "The fullscreen extension production hook was not installed.");
            var players = Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers");
            var player = players[title.BackgroundVariant];
            var sample = typeof(LovePlusBclanPanePlayer).GetMethod("Sample", Private);
            if (context == 0 && Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_GRID_REVIEW") == "1")
                CaptureGridReview(player, sample);
            foreach (var frame in finishMatrix ? new[] { 60f, 360f } : new[] { 0f, 60f, 150f, 360f })
            foreach (var size in Sizes)
            {
                sample.Invoke(player, new object[] { frame });
                var name = $"bg{title.BackgroundVariant:00}-girl{context % 3}-{size.x}x{size.y}-frame{frame:000}";
                var compositeBefore = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                var oldPortrait = Get<Camera>(compositeBefore, "portraitCamera").targetTexture;
                LovePlusScenarioCapture.Capture(host, output, name, size.x, size.y, verify: () =>
                {
                    extension.RefreshNow();
                    var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                    Require(composite != null, "Merged TitleGirl composite is missing.");
                    composite.RefreshViewport();
                    var camera = Get<Camera>(composite, "portraitCamera");
                    Require(camera != null && camera.enabled, "TitleGirl camera is not active.");
                    if (oldPortrait != null && oldPortrait != camera.targetTexture)
                        Require(!oldPortrait.IsCreated(), "Resizing Title retained the previous portrait GPU target.");
                    camera.Render();
                    if (frame == 60) VerifyPortraitPixels(camera);
                    Require(composite.GetComponent<RawImage>().enabled &&
                        Get<GameObject>(host, "characterRoot").activeInHierarchy,
                        "TitleGirl is absent from the merged Title page.");
                    var intro = Get<GameObject>(host, "titleRoot").transform.Find("Title Intro");
                    var logo = intro.Find("Title Logo Layer");
                    var girl = intro.Find("Title BG Girl");
                    Require(logo != null && girl != null && logo.gameObject.activeInHierarchy &&
                        logo.GetSiblingIndex() < girl.GetSiblingIndex(), "The established Logo < Girl layer order changed.");
                    Require(Get<GameObject>(host, "titleTouchRoot").activeInHierarchy,
                        "Touch Start was separated from the merged Title page.");
                    var band = Get<GameObject>(host, "titleRoot").transform.Find("Native Title vertical-line");
                    var white = band.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "Pic_Tit_back_WLv");
                    var bandCorners = new Vector3[4];
                    white.GetWorldCorners(bandCorners);
                    var titleRect = (RectTransform)Get<GameObject>(host, "titleRoot").transform;
                    Require(bandCorners.Min(point => titleRect.InverseTransformPoint(point).y) <= -4.99f,
                        "The visible white Title strip exposes the grid seam.");
                    var bounds = extension.ViewportBounds;
                    Require(Mathf.Abs(bounds.width * bounds.height - extension.BackdropArea) < bounds.width,
                        "Fullscreen extension did not cover the capture viewport.");
                });
                Samples.Add(new { name, girl = context % 3, background = title.BackgroundVariant,
                    fixtureClock, size.x, size.y, frame, selectedToken = playback.SelectedToken.ToString("x16"),
                    extension.ActiveTileCount, extension.MeshTextureName, viewport = new
                    {
                        x = extension.ViewportBounds.x, y = extension.ViewportBounds.y,
                        width = extension.ViewportBounds.width, height = extension.ViewportBounds.height
                    } });
            }
        }

        private static void RefreshCaptionOutlines()
        {
            foreach (var outline in Get<GameObject>(host, "titleRoot").GetComponentsInChildren<LovePlusTitleCaptionOutline>())
                outline.RefreshPixelWidth();
            Canvas.ForceUpdateCanvases();
        }

        private static void CaptureFeedback()
        {
            var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
            var root = Get<GameObject>(host, "titleRoot").transform;
            footerCaptions = root.GetComponentsInChildren<Text>().Where(text =>
                text.name == "Application Version" || text.name == "Copyright Text").ToArray();
            footerFonts = footerCaptions.Select(text => text.font).ToArray();
            Require(footerFonts.Distinct().Count() == 1 && footerCaptions.Select(text => text.fontSize).Distinct().Count() == 1,
                "Title footer must share one font and font size.");
            Samples.Add(new { footerPhase = "touch", fonts = footerCaptions.Select(text => new {
                text.name, font = text.font.name, fontId = text.font.GetInstanceID(),
                textId = text.GetInstanceID(), text.fontSize,
                outlinePixels = text.GetComponent<LovePlusTitleCaptionOutline>().PixelWidth }).ToArray() });
            title.OnTouchPressed(); title.OnTouchReleased(false);
            Vector2 Span(string name)
            {
                var pane = root.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == name);
                var corners = new Vector3[4]; pane.GetWorldCorners(corners);
                var points = corners.Select(point => root.InverseTransformPoint(point)).ToArray();
                return new Vector2(points.Max(point => point.x) - points.Min(point => point.x),
                    points.Max(point => point.y) - points.Min(point => point.y));
            }
            void Capture(string label, Vector2Int size)
            {
                LovePlusScenarioCapture.Capture(host, output, label + $"-{size.x}x{size.y}", size.x, size.y,
                    verify: () =>
                    {
                        var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                        composite.RefreshViewport();
                        Get<Camera>(composite, "portraitCamera").Render();
                        RefreshCaptionOutlines();
                        foreach (var caption in root.GetComponentsInChildren<Text>().Where(text =>
                                     text.name == "Touch Start Text" || text.name == "Application Version" || text.name == "Copyright Text"))
                        {
                            Require(caption.cachedTextGenerator.vertexCount > 4 &&
                                    caption.GetComponent<Outline>().effectColor == Color.white,
                                "Title live caption produced no glyphs or lost its outline: " + caption.name);
                            var outline = caption.GetComponent<Outline>();
                            var canvas = caption.canvas;
                            var rect = caption.rectTransform;
                            var origin = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(Vector3.zero));
                            var x = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                                rect.TransformPoint(new Vector3(outline.effectDistance.x, 0, 0)));
                            var y = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                                rect.TransformPoint(new Vector3(0, outline.effectDistance.y, 0)));
                            var expectedPixels = caption.name == "Touch Start Text" ? 2 : 3;
                            Require(Mathf.Abs(Vector2.Distance(origin, x) - expectedPixels) < .02f &&
                                    Mathf.Abs(Vector2.Distance(origin, y) - expectedPixels) < .02f,
                                "Title outline has the wrong display pixel width: " + caption.name);
                            var points = caption.cachedTextGenerator.verts.Take(caption.cachedTextGenerator.vertexCount - 4)
                                .Select(vertex => RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                                    rect.TransformPoint(vertex.position / caption.pixelsPerUnit))).ToArray();
                            Require(points.Min(point => point.x) >= 1 && points.Max(point => point.x) <= size.x - 1 &&
                                    points.Min(point => point.y) >= 1,
                                "Title caption ink exceeds the viewport: " + caption.name);
                        }
                    });
            }
            foreach (var size in Sizes) Capture("live-title", size);
            Require(Mathf.Abs(Span("Pic_Tit_back_WLv").y - 92f) < .001f &&
                    Mathf.Abs(Span("Pic_Tit_back_WL").x - 108.1f) < .001f,
                "The merged Title strips did not retain their 15 percent thickness increase.");
            if (Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_STRIP_REVIEW") == "1")
            {
                var band = root.Find("Native Title vertical-line");
                var upright = root.Find("Native Title horizontal-line");
                var portrait = root.Find("Title Intro/Title BG Girl").GetComponent<RawImage>();
                var previousPortrait = portrait.enabled;
                var logo = (RectTransform)root.Find("Title Intro/Title Logo Layer/Native Title logo");
                var previousLogoPosition = logo.anchoredPosition;
                try
                {
                    portrait.enabled = false;
                    foreach (var size in Sizes)
                    foreach (var thicker in new[] { false, true })
                    {
                        var scale = band.localScale; scale.x = thicker ? 1.15f : 1f; band.localScale = scale;
                        scale = upright.localScale; scale.y = thicker ? 1.15f : 1f; upright.localScale = scale;
                        var position = previousLogoPosition;
                        if (!thicker) position.y = 35f;
                        logo.anchoredPosition = position;
                        Capture(thicker ? "white-strips-after" : "white-strips-before", size);
                    }
                }
                finally
                {
                    portrait.enabled = previousPortrait;
                    logo.anchoredPosition = previousLogoPosition;
                    var scale = band.localScale; scale.x = 1.15f; band.localScale = scale;
                    scale = upright.localScale; scale.y = 1.15f; upright.localScale = scale;
                }
            }
            var touchOpacity = root.GetComponentsInChildren<CanvasGroup>(true)
                .Single(group => group.name == "Pic_btn01_text");
            for (var tick = 0; tick <= 210; tick++)
            {
                if (tick > 0) title.AdvancePresentation(1f / 60f);
                Samples.Add(new { blinkTick = tick, alpha = touchOpacity.alpha });
                if (tick % 10 == 0) Capture("idle-blink-" + tick.ToString("000"), new Vector2Int(720, 1600));
            }
            Require(touchOpacity.alpha > .99f, "Touch Start did not complete its slow blink cycle.");
            var bandHeight = Span("Pic_Tit_back_WLv").y;
            title.OnTouchStart();
            for (var tick = 0; tick <= 20; tick++)
            {
                if (tick > 0) title.AdvancePresentation(1f / 60f);
                var band = Span("Pic_Tit_back_WLv");
                var upright = Span("Pic_Tit_back_WL");
                Require(Mathf.Abs(band.y - bandHeight) < .001f, "The real Title horizontal band collapsed on Touch Start.");
                Samples.Add(new { tick, title.OriginalUiState, bandHeight = band.y, uprightWidth = upright.x });
                if (tick % 5 == 0) Capture("touch-exit-" + tick.ToString("00"), new Vector2Int(720, 1600));
            }
        }

        private static void CaptureGridReview(LovePlusBclanPanePlayer player, MethodInfo sample)
        {
            var root = Get<GameObject>(host, "titleRoot").transform;
            var grouped = new[] { root.Find("Native Title vertical-line"), root.Find("Native Title highlight-marks"),
                root.Find("Title Intro/Title Logo Layer/Native Title logo") }.Cast<RectTransform>().ToArray();
            var positions = grouped.Select(rect => rect.anchoredPosition).ToArray();
            var enabled = LovePlusHighDefinitionUi.Enabled;
            try
            {
                sample.Invoke(player, new object[] { 60f });
                for (var mode = 0; mode < 3; mode++)
                {
                    for (var index = 0; index < grouped.Length; index++)
                        grouped[index].anchoredPosition = positions[index] + (mode == 0 ? new Vector2(0, 15) : Vector2.zero);
                    LovePlusHighDefinitionUi.SetEnabled(mode == 2);
                    foreach (var size in Sizes)
                        LovePlusScenarioCapture.Capture(host, output, $"grid-review-{mode}-{size.x}x{size.y}", size.x, size.y,
                            verify: () =>
                            {
                                Get<LovePlusTitleBackgroundExtension>(host, "titleBackgroundExtension").RefreshNow();
                                var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                                composite.RefreshViewport();
                                Get<Camera>(composite, "portraitCamera").Render();
                            });
                }
            }
            finally
            {
                for (var index = 0; index < grouped.Length; index++) grouped[index].anchoredPosition = positions[index];
                LovePlusHighDefinitionUi.SetEnabled(enabled);
            }
        }

        private static void Stop(string error)
        {
            if (stopping) return;
            stopping = true;
            if (error != null) failure = error;
            EditorApplication.update -= Tick;
            if (host != null) Set(host, "loverEditorClock", null);
            EditorApplication.isPlaying = false;
        }

        private static void VerifyPortraitPixels(Camera camera)
        {
            var target = camera.targetTexture;
            Require(target != null, "TitleGirl has no portrait render target.");
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var colors = pixels.GetPixels32();
                Require(colors.Count(pixel => pixel.a > 200) > target.width * target.height / 100,
                    "The real TitleGirl produced no visible opaque portrait pixels.");
                Require(colors.Skip(target.width * (target.height - 2)).Count(pixel => pixel.a > 200) < target.width / 100,
                    "The merged TitleGirl was cropped at the top of the portrait viewport.");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static T Get<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static void Set(object owner, string name, object value) =>
            owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static void Call(string method) => typeof(LovePlusDemoBootstrap).GetMethod(method, Private)
            .Invoke(host, null);
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
