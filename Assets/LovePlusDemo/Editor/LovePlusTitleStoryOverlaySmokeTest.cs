using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleStoryOverlaySmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<string> Failures = new();
        private static readonly List<object> Samples = new();
        private static LovePlusDemoBootstrap host;
        private static LovePlusTitlePresentationController title;
        private static LovePlusBclanPanePlayer background;
        private static string output, oldSaveRoot;
        private static bool oldSkip, oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, visit;
        private static double deadline, next;
        private static float beforeFrame, beforeElapsed;
        private static double dispatchMs;
        private static bool lineFinished;
        private const string SelectionKey = "LovePlus.FileSelect.LastSelectedSlot";
        private static bool hadSelection;
        private static int oldSelection;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_STORY_OUTPUT") ?? "Builds/tmp/title-story-overlay");
            Directory.CreateDirectory(output);
            var saves = Path.Combine(output, "saves");
            if (Directory.Exists(saves)) Directory.Delete(saves, true);
            Directory.CreateDirectory(saves);
            var fixture = Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_STORY_SAVE_FIXTURE");
            if (!string.IsNullOrEmpty(fixture))
            {
                foreach (var slot in new[] {"save01", "save02", "save03"})
                foreach (var extension in new[] {".json", ".bak"})
                {
                    var input = Path.Combine(fixture,slot+extension);
                    if (File.Exists(input)) File.Copy(input,Path.Combine(saves,slot+extension),true);
                }
            }
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            hadSelection = PlayerPrefs.HasKey(SelectionKey);
            oldSelection = PlayerPrefs.GetInt(SelectionKey);
            PlayerPrefs.DeleteKey(SelectionKey); PlayerPrefs.Save();
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output,"saves"));
            oldSkip = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Failures.Clear(); Samples.Clear(); host = null; stage = 0; stopping = false;
            EditorApplication.playModeStateChanged += State;
            Application.logMessageReceived += Log;
            EditorApplication.isPlaying = true;
        }

        private static void Log(string message,string stack,LogType type)
        {
            if (type == LogType.Exception) { Failures.Add(message+"\n"+stack); Stop(); }
        }

        private static void State(PlayModeStateChange value)
        {
            if (value == PlayModeStateChange.EnteredPlayMode)
            {
                // Physical hit tests need a portrait viewport too; a hidden
                // Editor's default landscape GameView can put the footer offscreen.
                Screen.SetResolution(360,800,false);
                deadline = EditorApplication.timeSinceStartup+240;
                EditorApplication.update += Tick;
            }
            if (value != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= State; Application.logMessageReceived -= Log;
            EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",oldSaveRoot);
            if (hadSelection) PlayerPrefs.SetInt(SelectionKey,oldSelection);
            else PlayerPrefs.DeleteKey(SelectionKey);
            PlayerPrefs.Save();
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldSkip;
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
            File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new {
                passed=Failures.Count==0, failures=Failures, samples=Samples,
                scope=Environment.GetEnvironmentVariable("LOVEPLUS_PASSWORD_PREVIEW") == "1"
                    ? "Actual Title -> Game Settings -> Password; keyboard, cell pointer/caret, invalid, success, duplicate, special, legacy detection and Back; isolated saves, two aspect ratios."
                    : "Actual cold Title -> native Story button -> FileSelect -> back, repeated visit, new-profile cancellation and other-screen return; isolated saves. CPU dispatch measurements are Editor only."
            },Formatting.Indented));
            Debug.Log("LOVEPLUS_TITLE_STORY_OVERLAY_"+(Failures.Count==0?"OK":"FAILED")+": "+output);
            EditorApplication.Exit(Failures.Count==0?0:1);
        }

        private static T Get<T>(object value,string field) => (T)value.GetType().GetField(field,Private).GetValue(value);
        private static void Call(string method,params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(method,Private).Invoke(host,args);
        private static float Frame() => Get<LovePlus.UiAnimation.LovePlusUiAnimationClock>(background,"clock").Frame;
        private static void Need(bool condition,string error) { if (!condition) Failures.Add(error); }
        private static void Capture(string name)
        {
            foreach (var size in new[] {new Vector2Int(720,1600),new Vector2Int(768,1024)})
                LovePlusScenarioCapture.Capture(host,output,name+$"-{size.x}x{size.y}",size.x,size.y,
                    verify:()=> {
                        foreach(var outline in Get<GameObject>(host,"titleRoot").GetComponentsInChildren<LovePlusTitleCaptionOutline>())outline.RefreshPixelWidth();
                    });
        }

        private static void VerifyMenuPointerOwnership()
        {
            var root = Get<GameObject>(host, "titleRoot");
            var controls = Enumerable.Range(1, 6).Select(index => root.GetComponentsInChildren<Transform>()
                .Single(node => node.name == "Title Menu Button " + index).GetComponentInChildren<Button>()).ToArray();
            var pack = Get<LovePlusTitlePresentationPack>(host, "titlePresentationPack");
            var players = Get<LovePlusBclanPanePlayer[]>(host, "titleMenuAnimationPlayers");
            var animation = typeof(LovePlusBclanPanePlayer).GetField("document", Private);
            var pointer = new PointerEventData(EventSystem.current) { pointerId = 17, button = PointerEventData.InputButton.Left };
            void Expect(int pressed, string step)
            {
                for (var i = 0; i < 6; i++)
                    Need(ReferenceEquals(animation.GetValue(players[i]), pack.menu.button.Act(i == pressed ? 2 : 1)),
                        "Title pointer " + step + ": unexpected pressed/idle animation at " + i);
            }
            void Send(int item, ExecuteEvents.EventFunction<IPointerEnterHandler> handler) =>
                ExecuteEvents.Execute(controls[item].gameObject, pointer, handler);
            Expect(-1, "idle");
            for (var i = 0; i < 6; i++) { Send(i, ExecuteEvents.pointerEnterHandler); Expect(-1, "slide from outside"); }
            ExecuteEvents.Execute(controls[0].gameObject, pointer, ExecuteEvents.pointerDownHandler);
            Expect(0, "actual down");
            ExecuteEvents.Execute(controls[0].gameObject, pointer, ExecuteEvents.pointerExitHandler);
            for (var i = 1; i < 6; i++) { Send(i, ExecuteEvents.pointerEnterHandler); Expect(0, "held slide across neighbours"); }
            ExecuteEvents.Execute(controls[0].gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Expect(-1, "release away from original");
            ExecuteEvents.Execute(controls[2].gameObject, pointer, ExecuteEvents.pointerDownHandler);
            var other = new PointerEventData(EventSystem.current) { pointerId = 18, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(controls[3].gameObject, other, ExecuteEvents.pointerDownHandler);
            Expect(2, "second contact cannot steal press");
            ExecuteEvents.Execute(controls[3].gameObject, other, ExecuteEvents.pointerUpHandler);
            Expect(2, "unrelated release cannot clear press");
            ExecuteEvents.Execute(controls[2].gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Expect(-1, "owner release");
            Debug.Log("LOVEPLUS_TITLE_POINTER_SEQUENCE_CHECKED actual controls, outside slide, held slide, release and pointer ownership");
        }

        private static IEnumerator VerifyTitleDebugEntries(LovePlusGameSettingsOverlay overlay)
        {
            var debug = Get<GameObject>(overlay, "debugMenuRoot");
            void Click(string name) => debug.GetComponentsInChildren<Button>().Single(button => button.name == name).onClick.Invoke();
            Click("Debug Interaction Test");
            yield return WaitTitleNavigation();
            var girls = Get<GameObject>(overlay, "interactionTestGirls");
            Need(girls.activeInHierarchy && girls.GetComponentsInChildren<Button>().Count(button =>
                button.name.StartsWith("Debug Interaction Girl ")) == 3, "Title must share the three-heroine interaction picker.");
            overlay.Back();
            yield return WaitTitleNavigation();
            Click("Debug Date Travel");
            yield return WaitTitleNavigation();
            var page = Get<GameObject>(host, "dateTravelDebugPage");
            Need(page != null && page.transform.parent == Get<GameObject>(host, "titleRoot").transform,
                "Title date/travel content must be in front of its opaque Title background, not beneath the room UI root.");
            Need(page != null && page.activeInHierarchy && page.GetComponentsInChildren<Button>().Count(button =>
                button.name.StartsWith("Debug Activity Group ")) == 8, "Title must expose all eight date/travel groups.");
            Capture("title-date-travel-debug");
            // Active objects can still be hidden behind an opaque sibling. Check the rendered heading too.
            var screenshot = new Texture2D(2, 2);
            try
            {
                screenshot.LoadImage(File.ReadAllBytes(Path.Combine(output, "title-date-travel-debug-720x1600.png")));
                var pixels = screenshot.GetPixels32();
                var ink = 0;
                for (var y = 180; y < 300; y++)
                for (var x = 200; x < 520; x++)
                {
                    var pixel = pixels[(screenshot.height - 1 - y) * screenshot.width + x];
                    if (pixel.r < 110 && pixel.g < 110 && pixel.b < 110) ink++;
                }
                Need(ink > 200, "Date/travel heading is active but hidden behind the Title background.");
            }
            finally { UnityEngine.Object.DestroyImmediate(screenshot); }
            page.GetComponentsInChildren<Button>().Single(button => button.name == "Debug Activity Group 0").onClick.Invoke();
            yield return WaitTitleNavigation();
            page = Get<GameObject>(host, "dateTravelDebugPage");
            Need(page.GetComponentsInChildren<Button>().Any(button => button.name.StartsWith("Debug Activity Case ")),
                "Title date/travel group did not show real cases.");
            page.GetComponentsInChildren<Button>().Single(button => button.name == "Debug Activity Back").onClick.Invoke();
            yield return WaitTitleNavigation();
            Get<GameObject>(host, "dateTravelDebugPage").GetComponentsInChildren<Button>()
                .Single(button => button.name == "Debug Activity Back").onClick.Invoke();
            yield return WaitTitleNavigation();
            Need(debug.activeInHierarchy && overlay.IsVisible, "Date/travel Back returned to the room instead of Title debug.");
            var session = Get<LovePlusPersistentSession>(host, "persistentSession");
            if (!session.Progression.LoverMode.IsActive)
            {
                Click("Debug Camera Test");
                yield return WaitTitleNavigation();
                Need(Get<GameObject>(overlay, "debugNoticePage").activeInHierarchy,
                    "Camera prerequisite failure did not return to the Title debug host.");
                overlay.Back();
                yield return WaitTitleNavigation();
                Need(debug.activeInHierarchy, "Debug prerequisite Back lost its menu.");
            }
            Debug.Log("LOVEPLUS_TITLE_SHARED_DEBUG_OK debug entries, three heroines, eight groups, real case lists and host-aware Back");
        }

        private static IEnumerator WaitTitleNavigation()
        {
            while (Get<bool>(host, "titleSettingsTransitionBusy")) yield return null;
        }

        private static IEnumerator CheckOptionPages()
        {
            var overlay = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
            Need(overlay.IsVisible && Get<Slider>(overlay, "bgmSlider").gameObject.activeInHierarchy,
                "Sound/display did not open shared controls.");
            Capture("title-sound-display");
            var soundPage = Get<GameObject>(overlay, "overlayRoot");
            soundPage.GetComponentsInChildren<Button>().Single(button => button.name == "Interface Font Settings")
                .onClick.Invoke();
            yield return WaitTitleNavigation();
            Need(Get<GameObject>(overlay, "fontSettingsRoot").activeInHierarchy,
                "UI font settings did not open from the sound/display page.");
            Capture("title-ui-font-settings");
            overlay.Back();
            yield return WaitTitleNavigation();
            soundPage.GetComponentsInChildren<Button>().Single(button => button.name == "Story Font Settings")
                .onClick.Invoke();
            yield return WaitTitleNavigation();
            Capture("title-story-font-settings");
            overlay.Back();
            yield return WaitTitleNavigation();
            overlay.Back();
            yield return WaitTitleNavigation();
            var options = Get<GameObject>(host, "titleOptionsRoot");
            Need(options.activeInHierarchy && !overlay.IsVisible, "Sound/display Back lost its options host.");
            var rows = options.GetComponentsInChildren<LovePlusOptionMenuItem>();
            rows.Single(row => row.Label.text == "密码输入").onClick.Invoke();
            yield return WaitTitleNavigation();
            Need(Get<LovePlusPasswordPage>(host, "titlePasswordPage").IsVisible, "Password page did not open.");
            Call("BackFromTitleOptions");
            yield return WaitTitleNavigation();
            Need(options.activeInHierarchy && !Get<LovePlusPasswordPage>(host, "titlePasswordPage").IsVisible,
                "Password Back did not return to options.");
            rows.Single(row => row.Label.text == "调试菜单").onClick.Invoke();
            yield return WaitTitleNavigation();
            var debug = Get<GameObject>(overlay, "debugMenuRoot");
            Need(debug.activeInHierarchy &&
                 Mathf.Abs(debug.GetComponent<Image>().color.a - 0.24f) < 0.01f &&
                 Get<GameObject>(overlay, "cameraTestEntry").activeSelf &&
                 Get<GameObject>(overlay, "interactionTestEntry").activeSelf &&
                 Get<GameObject>(overlay, "dateTravelTestEntry").activeSelf,
                "Title must expose every shared room debug entry over its background.");
            Capture("title-debug");
            yield return VerifyTitleDebugEntries(overlay);
            debug.GetComponentsInChildren<Button>().Single(button => button.name == "Debug UI Components")
                .onClick.Invoke();
            yield return WaitTitleNavigation();
            overlay.Back();
            yield return WaitTitleNavigation();
            Need(debug.activeInHierarchy, "Component preview Back skipped the shared debug menu.");
            overlay.Back();
            yield return WaitTitleNavigation();
            Need(options.activeInHierarchy && !overlay.IsVisible, "Debug Back lost its options host.");
            beforeFrame = Frame();
            next = EditorApplication.timeSinceStartup + .4;
            stage = 11;
        }

        private static void Tick()
        {
            if (stopping) return;
            try
            {
                if (EditorApplication.timeSinceStartup>deadline) throw new TimeoutException("Story overlay stage "+stage);
                if (host==null) host=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host==null || !Get<bool>(host,"demoInitialized")) return;
                title=Get<LovePlusTitlePresentationController>(host,"titlePresentation");
                if (stage==0)
                {
                    if (title.OriginalUiState!="Touch") return;
                    Need(title.Phase==LovePlusTitlePhase.TouchStart,"Cold launch bypassed Touch Start.");
                    Capture("touch-caption");
                    background=Get<Dictionary<int,LovePlusBclanPanePlayer>>(host,"titleBackgroundPlayers")[title.BackgroundVariant];
                    var original=Get<Action<LovePlusTitleDispatch>>(title,"dispatch");
                    typeof(LovePlusTitlePresentationController).GetField("dispatch",Private).SetValue(title,(Action<LovePlusTitleDispatch>)(result=> {
                        lineFinished=Get<LovePlusBclanPanePlayer>(title,"horizontalLinePlayer").Finished;
                        var timer=System.Diagnostics.Stopwatch.StartNew();
                        original(result); dispatchMs=timer.Elapsed.TotalMilliseconds;
                    }));
                    title.OnTouchStart(); stage=1; return;
                }
                if (stage==1)
                {
                    if (!title.OriginalMenuReady) return;
                    var faces=Get<GameObject>(host,"titleRoot").GetComponentsInChildren<Image>()
                        .Where(image=>image.sprite?.name=="Com_btn_base").ToArray();
                    Need(faces.Length==6 && faces.All(image=>image.GetComponent<LovePlusTitleCaptionOutline>()?.PixelWidth==1),
                        "Title menu items lack their 1px face border.");
                    var footers=Get<GameObject>(host,"titleRoot").GetComponentsInChildren<Text>()
                        .Where(text=>text.name=="Application Version" || text.name=="Copyright Text").ToArray();
                    Need(footers.Length==2 && footers.All(text=>text.GetComponent<LovePlusTitleCaptionOutline>()?.PixelWidth==7),
                        "Title footer outline did not increase to 7px.");
                    VerifyMenuPointerOwnership();
                    Capture("menu-border");
                    visit=title.VisitCount;
                    beforeElapsed=Get<float>(title,"elapsedSeconds");
                    title.OnMenuButton(0); stage=10; return;
                }
                if (Get<bool>(host, "titleSettingsTransitionBusy")) return;
                if (stage == 10)
                {
                    var options = Get<GameObject>(host, "titleOptionsRoot");
                    if (!options.activeInHierarchy) return;
                    Need(lineFinished && title.StoryContentActive, "Options appeared before the white strip closed.");
                    Need(options.GetComponentInChildren<LovePlusTitleBar>().Label.text == "选项",
                        "Options must use the common TitleBar and its requested title.");
                    var header = options.GetComponentInChildren<LovePlusTitleBar>();
                    Need(header.transform.parent == Get<GameObject>(host, "titleOptionsMenu").transform,
                        "Options heading must attach to the full-screen host, not the inset safe area.");
                    var rows = options.GetComponentsInChildren<LovePlusOptionMenuItem>();
                    Need(rows.All(row => row.Label.fontSize == 14), "Options must use the smaller shared menu type.");
                    var expectedOptionLabels = new List<string> { "声音显示" };
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
                    expectedOptionLabels.Add("画质设置");
#endif
                    expectedOptionLabels.Add("密码输入");
                    if (host.IsDebugModeEnabled)
                        expectedOptionLabels.Add("调试菜单");
                    expectedOptionLabels.Add("关于");
                    Need(rows.Select(row => row.Label.text).SequenceEqual(expectedOptionLabels),
                        "Options did not show the requested common menu items: " +
                        string.Join(",", rows.Select(r => r.Label.text)));
                    Capture("title-options");
                    if (Environment.GetEnvironmentVariable("LOVEPLUS_PASSWORD_PREVIEW") == "1")
                    {
                        rows.Single(row => row.Label.text == "密码输入").onClick.Invoke();
                        // The page becomes visible after its outgoing animation.

                        next = EditorApplication.timeSinceStartup + .2;
                        stage = 901;
                        return;
                    }
                    var overlay = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
                    rows[0].onClick.Invoke();

                    stage = 13;
                    return;
                }
                if (stage == 13)
                {
                    var overlay = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
                    if (Get<Text>(overlay, "textSpeedPreview").text != "文字显示速度预览") return;
                    stage = 14;
                    host.StartCoroutine(CheckOptionPages());
                    return;
                }
                if (stage == 901)
                {
                    if (EditorApplication.timeSinceStartup < next) return;
                    var password = Get<LovePlusPasswordPage>(host, "titlePasswordPage");
                    Need(password.IsVisible, "Password page did not open.");
                    password.Input.ActivateInputField();
                    // InputField applies activation in LateUpdate. Do not
                    // assert focus in the same Editor update that requested it.
                    next = EditorApplication.timeSinceStartup + .2;
                    stage = 903;
                    return;
                }
                if (stage == 903)
                {
                    if (EditorApplication.timeSinceStartup < next) return;
                    var password = Get<LovePlusPasswordPage>(host, "titlePasswordPage");
                    LovePlusPasswordPageSmokeTest.CheckKeyboardAndPress(password);
                    next = EditorApplication.timeSinceStartup + .2;
                    stage = 902;
                    return;
                }
                if (stage == 902)
                {
                    if (EditorApplication.timeSinceStartup < next) return;
                    var page = Get<LovePlusPasswordPage>(host, "titlePasswordPage");
                    LovePlusPasswordPageSmokeTest.CheckCaret(page);
                    var rows = Get<GameObject>(host, "titleOptionsRoot").GetComponentsInChildren<LovePlusOptionMenuItem>(true);
                    // These synchronous redemption unit cases use an already
                    // mounted page. Navigation animation has its own frame suite.
                    var transition = page.TryPageTransition;
                    page.TryPageTransition = null;
                    try { LovePlusPasswordPageSmokeTest.Check(page, Capture, page.Show); }
                    finally { page.TryPageTransition = transition; }
                    Need(Get<GameObject>(host, "titleOptionsMenu").activeInHierarchy,
                        "Password Back lost the original options menu.");
                    Stop();
                    return;
                }
                if (stage == 11)
                {
                    if (EditorApplication.timeSinceStartup < next) return;
                    Need(Frame() != beforeFrame && Get<bool>(title, "bgmPlaybackStarted"),
                        "Title animation or BGM stopped behind Options.");
                    Call("BackFromTitleOptions");
                    stage = 12;
                    return;
                }
                if (stage == 12)
                {
                    if (!title.OriginalMenuReady) return;
                    Need(title.VisitCount == visit && Get<float>(title, "elapsedSeconds") >= beforeElapsed,
                        "Options Back restarted Title.");
                    Debug.Log("LOVEPLUS_TITLE_OPTIONS_OK: native strip, shared controls, nested Back and continuous Title");
                    title.OnMenuButton(1);
                    stage = 2;
                    return;
                }
                if (stage==2)
                {
                    if (!Get<GameObject>(host,"saveSelectRoot").activeInHierarchy) return;
                    Need(lineFinished,"Story content appeared before the white strip finished closing.");
                    Need(Get<GameObject>(host,"titleRoot").activeInHierarchy,"FileSelect hid the real Title background.");
                    beforeFrame=Frame(); next=EditorApplication.timeSinceStartup+1; stage=3; return;
                }
                if (EditorApplication.timeSinceStartup<next) return;
                if (stage==3)
                {
                    Need(Frame()!=beforeFrame,"Title background clock stopped behind FileSelect.");
                    Need(Get<bool>(title,"bgmPlaybackStarted"),"Title BGM stopped on Story dispatch.");
                    Need(Get<GameObject>(host,"saveSelectRoot").transform.Find("Fullscreen File Select Background")==null,
                        "FileSelect still owns a replacement BG07 instead of a transparent overlay.");
                    Samples.Add(new {phase="file-select",visit,dispatchMs,lineFinished,beforeFrame,afterFrame=Frame(),titleActive=Get<GameObject>(host,"titleRoot").activeSelf});
                    Capture("file-select");
                    if (Environment.GetEnvironmentVariable("LOVEPLUS_FILE_SELECT_REFINEMENT") == "1")
                    {
                        var paper = Get<GameObject>(host,"saveSelectForegroundRoot").transform.Find("Fitted File Select Content/Information Reveal/Upper Information Paper");
                        Need(paper != null && paper.GetComponent<LovePlusWindowFrame>() != null,
                            "FileSelect information is still a flat paper instead of TelephonePlus.");
                        Need(Get<GameObject>(host,"saveSelectForegroundRoot").GetComponentInChildren<LovePlusTexturedButton>() != null,
                            "FileSelect Back does not use the shared arced button.");
                        LovePlusFileSelectUiSmokeTest.Check(host,Capture);
                    }
                    Canvas.ForceUpdateCanvases();
                    var arrow=Get<GameObject>(host,"saveSelectRoot").GetComponentsInChildren<Button>()
                        .Single(button=>button.name=="Next Slot");
                    var position=RectTransformUtility.WorldToScreenPoint(Get<Canvas>(host,"canvas").worldCamera,
                        arrow.transform.TransformPoint(new Vector3(-9,0,0)));
                    var hits=new List<RaycastResult>();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) {position=position},hits);
                    Need(hits.Count>0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject)==arrow.gameObject,
                        "The central confirmation surface intercepted the next-arrow overlap: " +
                        string.Join(",",hits.Take(4).Select(hit=>hit.gameObject.name)) +
                        "; target="+position+"; raycast="+arrow.GetComponent<Image>().raycastTarget);
                    arrow.onClick.Invoke(); Call("UpdateSaveSelectAnimation",.4f);
                    Need(Get<int>(host,"selectedSaveSlot")==1,"Carousel selection broke.");
                    beforeElapsed=Get<float>(title,"elapsedSeconds");
                    Call("ReturnFromSaveSelect");
                    Call("UpdateSaveSelectAnimation", .13f);
                    var cards = Get<RectTransform[]>(host, "saveSlotCards");
                    Need(cards[1].localScale.x < cards[1].localScale.y && cards[0].anchoredPosition.x < -100f,
                        "Back must fold the cards in place before leaving.");
                    Capture("file-select-closing");
                    Call("ConfirmSaveSlot");
                    Need(Get<Coroutine>(host,"saveSlotLoadCoroutine") == null, "Closing accepted a load.");
                    next=EditorApplication.timeSinceStartup+.5; stage=4; return;
                }
                if (stage==4)
                {
                    if (!title.OriginalMenuReady) return;
                    Need(title.Phase==LovePlusTitlePhase.Menu && title.OriginalMenuReady,"FileSelect Back replayed Touch Start.");
                    Need(title.VisitCount==visit && Get<float>(title,"elapsedSeconds")>=beforeElapsed,"Back restarted the Title visit/background clock.");
                    Need(Get<bool>(title,"bgmPlaybackStarted"),"Back did not preserve Title music.");
                    Capture("back-menu");
                    if (Failures.Count>0) { Stop(); return; }
                    title.OnMenuButton(1); stage=5; return;
                }
                if (stage==5)
                {
                    if (!Get<GameObject>(host,"saveSelectRoot").activeInHierarchy) return;
                    Need(PlayerPrefs.GetInt(SelectionKey,-1)==1,"The accepted slot change was not persisted.");
                    typeof(LovePlusDemoBootstrap).GetField("selectedSaveSlot",Private).SetValue(host,0);
                    Call("ShowSaveSelect");
                    Need(Get<int>(host,"selectedSaveSlot")==1,"Reopening FileSelect lost the persisted choice after clearing session selection.");
                    PlayerPrefs.SetInt(SelectionKey,2); PlayerPrefs.Save();
                    typeof(LovePlusDemoBootstrap).GetField("selectedSaveSlot",Private).SetValue(host,0);
                    Call("ShowSaveSelect");
                    Need(Get<int>(host,"selectedSaveSlot")==2,"A saved third-slot preference was ignored.");
                    Call("UpdateSaveSelectAnimation", 1f);
                    Capture("remembered-third-slot");
                    PlayerPrefs.SetInt(SelectionKey,99); Call("ShowSaveSelect");
                    Need(Get<int>(host,"selectedSaveSlot")==0,"Invalid selection preference did not fall back to the first slot.");
                    PlayerPrefs.SetInt(SelectionKey,1); PlayerPrefs.Save(); Call("ShowSaveSelect");
                    Need(Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,"Restoring the selected slot automatically loaded the save.");
                    Call("ShowNewGameSetup");
                    Need(Get<GameObject>(host,"newGameRoot").activeInHierarchy,"New-profile content did not open.");
                    Need(Get<GameObject>(host,"titleRoot").activeInHierarchy,"New-profile flow hid its Title host.");
                    Call("ShowSaveSelect");
                    Need(Get<GameObject>(host,"saveSelectRoot").activeInHierarchy,"Profile cancellation lost FileSelect.");
                    Need(Get<int>(host,"selectedSaveSlot")==1,"Profile cancellation lost the remembered selection.");
                    Debug.Log("LOVEPLUS_FILE_SELECT_MEMORY_OK: persisted slot, session reset, invalid preference, profile cancel, no automatic load");
                    Call("UpdateSaveSelectAnimation", 1f);
                    Call("ReturnFromSaveSelect"); next=EditorApplication.timeSinceStartup+.5; stage=6; return;
                }
                if (stage==6)
                {
                    if (!title.OriginalMenuReady) return;
                    Call("ShowDaily"); Call("ShowTitle"); next=EditorApplication.timeSinceStartup+.5; stage=7; return;
                }
                if (stage==7)
                {
                    Need(title.Phase==LovePlusTitlePhase.Menu && title.OriginalMenuReady,"Other-screen return did not go directly to Title menu.");
                    Need(Get<LovePlusTitleGirlPlayback>(host,"titleGirlPlayback")?.Active!=true,"Return replayed BG Girl greeting.");
                    Samples.Add(new {phase="other-screen-return",title.VisitCount,state=title.OriginalUiState});
                    Stop();
                }
            }
            catch(Exception exception) { Failures.Add(exception.ToString()); Stop(); }
        }

        private static void Stop()
        {
            if(stopping)return;
            stopping=true; EditorApplication.update-=Tick; EditorApplication.isPlaying=false;
        }
    }
}
