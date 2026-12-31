using System;
using System.IO;
using System.Runtime.InteropServices;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Experiments
{
    public sealed class PrismMobileHost : MonoBehaviour
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_choose(string receiverObjectName, string destDirPath);
#endif

        Canvas owner;
        UnityScenarioAudioSink homeAudio;
        bool previousMusicMute;
        EventSystem ownedEventSystem;
        Canvas overlayCanvas;
        LovePlusTexturedButton exitButton;
        LovePlusTexturedButton switchButton;
        LovePlusTexturedButton pauseButton;
        LovePlusTexturedButton shioriButton;
        LovePlusTexturedButton pastelButton;
        ScreenOrientation previous;
        bool prevAutoLeft, prevAutoRight, prevAutoPortrait, prevAutoPortraitDown;
        bool suppressEntryFade;
        bool managedByWhiteTransition;
        bool closingWithTransition;
        Func<Action, bool> customExitHandler;
        int lastScreenW, lastScreenH;
        float openedAt;
        float transitionFade = 1f;
        PrismDuelView view;
        Font font;
        PrismAudio sound;
        Bee.ArcadeCompanion companion;
        string message;
        bool closed, picking;
        AndroidJavaClass picker;

        ScenarioGameState saveState;
        Action onSaveMutated;
        int activeHeroine, partner = -1, personality;
        bool testMode;
        string defaultInitials = "YOU";
        LovePlusCommittedFashionState outfit;
        LovePlusPerformanceLibrary performance;
        LovePlusContentScanResult scan;

        internal bool Closed => closed;
        string FileName => Path.Combine(Application.persistentDataPath, "PrismDuel.zip");

        internal void SetPartnerContext(ScenarioGameState state, int activeGirl, int partnerGirl,
            int partnerPersonality, string initials, bool testing, Action onMutated,
            LovePlusCommittedFashionState dateOutfit = null,
            LovePlusPerformanceLibrary perfLib = null,
            LovePlusContentScanResult contentScan = null)
        {
            saveState = state;
            activeHeroine = activeGirl;
            partner = partnerGirl;
            personality = partnerPersonality;
            defaultInitials = initials ?? "YOU";
            testMode = testing;
            onSaveMutated = onMutated;
            outfit = dateOutfit;
            performance = perfLib;
            scan = contentScan;
        }

        static string FindIosDocumentsSupplement()
        {
            try
            {
                var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (!string.IsNullOrEmpty(docs))
                {
                    var p = Path.Combine(docs, "PrismDuel.zip");
                    if (File.Exists(p)) return p;
                }
            }
            catch { /* ignore */ }
            return null;
        }

        void BuildOverlayUi()
        {
            if (EventSystem.current == null)
            {
                ownedEventSystem = new GameObject("PrismMobileEventSystem", typeof(EventSystem), typeof(StandaloneInputModule))
                    .GetComponent<EventSystem>();
            }
            else
            {
                EventSystem.current.enabled = true;
            }

            // Keep overlayCanvas at scene root rather than under transform, because L+ / Lover Room
            // hosts may be parented under a disabled Canvas hierarchy (owner.enabled = false).
            var canvasObj = new GameObject("PrismMobileOverlayCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlayCanvas = canvasObj.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 500;

            var scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(480f, 240f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            // Full-screen black backdrop behind OnGUI and UGUI controls so UGUI buttons stay unobstructed.
            var bgObj = new GameObject("BlackBackdrop", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(canvasObj.transform, false);
            var bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImg = bgObj.GetComponent<Image>();
            bgImg.color = Color.black;
            bgImg.raycastTarget = false;

            var compactSize = new Vector2(39f, 26f);
            var compactPadding = new RectOffset(1, 1, 1, 1);

            exitButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "Prism Exit", "退出",
                Vector2.zero, compactSize, () =>
                {
                    if (view != null && view.HandleTopExitClick()) RequestClose();
                }, compactPadding, 12);
            exitButton.navigation = new Navigation { mode = Navigation.Mode.None };

            switchButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "Prism Switch Roster", "切换",
                Vector2.zero, compactSize, () => view?.HandleSwitchRosterClick(), compactPadding, 12);
            switchButton.navigation = new Navigation { mode = Navigation.Mode.None };

            pauseButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "Prism Pause", "暂停",
                Vector2.zero, compactSize, () => view?.HandlePauseClick(), compactPadding, 12);
            pauseButton.navigation = new Navigation { mode = Navigation.Mode.None };

            shioriButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "Prism Shiori", "诗织",
                Vector2.zero, compactSize, () => view?.HandleShioriClick(), compactPadding, 12);
            shioriButton.navigation = new Navigation { mode = Navigation.Mode.None };

            pastelButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "Prism Pastel", "帕斯特尔",
                Vector2.zero, new Vector2(46f, 26f), () => view?.HandlePastelClick(), compactPadding, 10);
            pastelButton.navigation = new Navigation { mode = Navigation.Mode.None };

            SetAllOverlayButtonsActive(false);
        }

        void SetAllOverlayButtonsActive(bool active)
        {
            if (exitButton) exitButton.gameObject.SetActive(active);
            if (switchButton) switchButton.gameObject.SetActive(active);
            if (pauseButton) pauseButton.gameObject.SetActive(active);
            if (shioriButton) shioriButton.gameObject.SetActive(active);
            if (pastelButton) pastelButton.gameObject.SetActive(active);
        }

        void UpdateOverlayUi(bool readyOrientation)
        {
            // Exit / Switch / Pause / Secret buttons are now rendered with translucent Scd_Calendar_T_Frame
            // directly in PrismDuelView.DrawMobile so they share the exact visual style of A / B.
            SetAllOverlayButtonsActive(false);
        }

        internal void Open(Canvas canvas, Font uiFont, UnityScenarioAudioSink audio, Vector3 volumes)
        {
            font = uiFont;
            if (audio)
            {
                previousMusicMute = audio.IsModeMuted(ScenarioAudioBus.BackgroundMusic);
                audio.SetModeMuted(ScenarioAudioBus.BackgroundMusic, true);
                homeAudio = audio;
            }
            var initialZip = File.Exists(FileName) ? FileName : (FindIosDocumentsSupplement() ?? FileName);
            sound = new PrismAudio(gameObject, initialZip, volumes);
            var voiceLoader = GetComponentInParent<LovePlusExternalScenarioVoiceLoader>();
            companion = new Bee.ArcadeCompanion(this, voiceLoader, volumes.z);
            companion.SetOutfit(outfit, performance, scan);

            owner = canvas.enabled ? canvas : null;
            if (owner) owner.enabled = false;
            BuildOverlayUi();

            previous = Screen.orientation;
            prevAutoLeft = Screen.autorotateToLandscapeLeft;
            prevAutoRight = Screen.autorotateToLandscapeRight;
            prevAutoPortrait = Screen.autorotateToPortrait;
            prevAutoPortraitDown = Screen.autorotateToPortraitUpsideDown;
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            openedAt = Time.realtimeSinceStartup;
            transitionFade = (suppressEntryFade || managedByWhiteTransition) ? 0f : 1f;
            ApplyOrientation();
            Load(initialZip);
        }

        internal void SuppressEntryFade()
        {
            suppressEntryFade = true;
            transitionFade = 0f;
        }

        internal void SetManagedByWhiteTransition()
        {
            managedByWhiteTransition = true;
            suppressEntryFade = true;
            transitionFade = 0f;
        }

        internal void SetCustomExitHandler(Func<Action, bool> handler) => customExitHandler = handler;

        void ApplyOrientation()
        {
            transitionFade = (suppressEntryFade || managedByWhiteTransition) ? 0f : 1f;
            if (managedByWhiteTransition || !Application.isMobilePlatform) return;
            // Lock deterministically to one landscape side (respecting if the device is already held in LandscapeRight)
            // without switching to AutoRotation afterward, preventing any secondary 180-degree flip after entering.
            bool preferRight = Screen.orientation == ScreenOrientation.LandscapeRight ||
                               Input.deviceOrientation == DeviceOrientation.LandscapeRight;
            LovePlusDemoBootstrap.RequestMobileLandscapeOrientation(preferRight);
        }

        void SyncCompanionMode()
        {
            if (view == null || companion == null) return;
            view.Companion = companion;
            ApplyOrientation();
            if (view.PartnerMode)
            {
                int p = partner >= 0 ? partner : activeHeroine;
                companion.SetOutfit(outfit, performance, scan);
                companion.StartSession(p, personality, Environment.TickCount);
            }
            else
            {
                companion.StopModel();
            }
        }

        void Load(string path)
        {
            var next = new PrismDuelView();
            next.ConfigureContext(saveState, activeHeroine, partner, personality, defaultInitials, testMode, onSaveMutated);
            try
            {
                bool isExternalImport = path != FileName && File.Exists(path);
                using (var source = new PrismMobileArt(path, isExternalImport)) next.OpenMobile(source, font);
                if (isExternalImport)
                {
                    if (view != null)
                    {
                        using (var pack = new LovePlusResources.Supplement(path))
                            if (pack.LoadBytes("Audio/SAR_SE_PZL05.ogg") == null && pack.LoadBytes("Audio/SAR_SE_PZL05.pcm") == null)
                                throw new InvalidDataException("No audio in update");
                    }
                    if (File.Exists(FileName)) File.Replace(path, FileName, null);
                    else File.Copy(path, FileName, true);
                }
                view?.Dispose();
                view = next;
                sound.Reload();
                view.Sound = sound;
                SyncCompanionMode();
                if (isExternalImport) sound.Cue(5);
                message = null;
            }
            catch (Exception e)
            {
                next.Dispose();
                message = path == FileName ? "LPK 图片不完整，可选择备用 ZIP" : "请重新选择 PrismDuel-OGG.zip";
                Debug.LogWarning(e.Message);
            }
        }

        void Import()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                picking = true;
                picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker");
                picker.CallStatic("chooseSave", gameObject.name, Application.temporaryCachePath);
            }
            catch (Exception e) { FinishImport("error"); Debug.LogWarning(e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                var doc = FindIosDocumentsSupplement();
                if (doc != null) { Load(doc); return; }
                picking = true;
                lp_save_choose(gameObject.name, Application.temporaryCachePath);
            }
            catch (Exception e) { FinishImport("error"); Debug.LogWarning(e.Message); }
#elif UNITY_EDITOR
            var path = UnityEditor.EditorUtility.OpenFilePanel("对战方块", "", "zip");
            if (path.Length == 0) return;
            File.Copy(path, FileName + ".tmp", true);
            Load(FileName + ".tmp");
#else
            message = "请将 PrismDuel.zip 放入应用数据目录";
#endif
        }

        void FinishImport(string result)
        {
            picking = false;
            picker?.Dispose();
            picker = null;
            var tmp = FileName + ".tmp";
            if (result == "ok") Load(tmp);
            else if (result != "cancel") message = "文件读取失败，请重新选择";
            if (File.Exists(tmp)) File.Delete(tmp);
        }

        public void OnPackCopyProgress(string value) { }
        public void OnPackError(string error) => FinishImport("error");
        public void OnPackSelected(string path)
        {
            if (!picking && picker == null) return;
            if (string.IsNullOrEmpty(path)) { FinishImport("cancel"); return; }
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Extension.ToLowerInvariant() != ".zip")
                    throw new InvalidDataException("Unexpected temporary file");
                File.Copy(path, FileName + ".tmp", true);
                if (file.DirectoryName == Path.GetFullPath(Application.temporaryCachePath))
                    file.Delete();
                FinishImport("ok");
            }
            catch (Exception ex) { Debug.LogWarning(ex.Message); FinishImport("error"); }
        }

        bool IsOrientationReadyOrFallback =>
            Screen.width >= Screen.height ||
            !Application.isMobilePlatform ||
            managedByWhiteTransition ||
            (Time.realtimeSinceStartup - openedAt >= 0.85f);

        void Update()
        {
            if (closingWithTransition) return;
            if (picking || picker != null) { UpdateOverlayUi(false); return; }
            if (Input.GetKeyDown(KeyCode.Escape) && (view == null || view.Back())) { RequestClose(); return; }
            if (view == null) { UpdateOverlayUi(false); return; }
            if (view.RequestTestReload)
            {
                view.RequestTestReload = false;
                partner = view.PartnerMode ? (partner >= 0 ? partner : activeHeroine) : -1;
                SyncCompanionMode();
            }
            bool readyOrientation = IsOrientationReadyOrFallback;
            UpdateOverlayUi(readyOrientation);
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                lastScreenW = Screen.width;
                lastScreenH = Screen.height;
                if (!suppressEntryFade && !managedByWhiteTransition) transitionFade = 1f;
            }
            if (!readyOrientation) { if (!suppressEntryFade && !managedByWhiteTransition) transitionFade = 1f; return; }
            suppressEntryFade = false;
            if (managedByWhiteTransition) transitionFade = 0f;
            else if (transitionFade > 0f) transitionFade = Mathf.Max(0f, transitionFade - Mathf.Min(Time.unscaledDeltaTime, .033f) / .22f);
            companion?.UpdateFrame();
            sound.Update();
            view.Touch();
            view.Tick();
            if (view != null && view.ShouldAutoExit) RequestClose();
        }

        void OnApplicationPause(bool suspended) { if (suspended) view?.Suspend(); }
        void OnApplicationFocus(bool focused) { if (!focused) view?.Suspend(); }

        void OnGUI()
        {
            var matrix = GUI.matrix;
            var color = GUI.color;
            var depth = GUI.depth;
            try
            {
                GUI.depth = -1000;
                GUI.matrix = Matrix4x4.identity;
                GUI.color = Color.white;
                var safe = PrismDuelView.Safe(Screen.width, Screen.height, Screen.safeArea);
                if (safe.width <= 0 || safe.height <= 0) return;
                bool readyOrientation = view != null && IsOrientationReadyOrFallback;
                if (view != null && readyOrientation)
                {
                    if (view.DrawMobile(safe)) RequestClose();
                    else if (view.RequestPack && !picking && picker == null)
                    {
                        view.RequestPack = false;
                        Import();
                    }
                    if (view != null && message != null && view.AtStart)
                    {
                        GUI.matrix = Matrix4x4.identity;
                        GUI.Label(safe, message, new GUIStyle(GUI.skin.label) { font = font, fontSize = 22, alignment = TextAnchor.UpperCenter });
                    }
                    if (transitionFade > .01f)
                    {
                        GUI.matrix = Matrix4x4.identity;
                        GUI.color = new Color(0f, 0f, 0f, transitionFade);
                        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                        GUI.color = Color.white;
                    }
                    return;
                }
                if (view != null)
                {
                    // While rotating into landscape, draw pure black (covered by white screen transition when launched from Room)
                    // instead of flashing a "请横屏游玩 / 返回" prompt.
                    GUI.matrix = Matrix4x4.identity;
                    GUI.color = Color.black;
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    return;
                }
                float k = Mathf.Min(safe.width / 480, safe.height / 240);
                GUI.matrix = Matrix4x4.TRS(safe.center, Quaternion.identity, new Vector3(k, k, 1));
                var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, alignment = TextAnchor.MiddleCenter };
                GUI.Label(new Rect(-240, -90, 480, 48), message ?? "首次游玩请选择 PrismDuel-OGG.zip", style);
                style = new GUIStyle(GUI.skin.button) { font = font, fontSize = 17 };
                if (!picking && picker == null && view == null && GUI.Button(new Rect(-110, -28, 220, 48), "选择资源包", style)) Import();
                if (!picking && picker == null && GUI.Button(new Rect(-110, 36, 220, 48), "返回", style)) RequestClose();
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        void RequestClose()
        {
            if (closingWithTransition || closed) return;
            if (customExitHandler != null)
            {
                closingWithTransition = true;
                if (customExitHandler(CloseImmediate)) return;
                closingWithTransition = false;
            }
            CloseImmediate();
        }

        void CloseImmediate() { enabled = false; Destroy(gameObject); }
        void OnDestroy() => OnDisable();
        void OnDisable()
        {
            if (closed) return;
            closed = true;
            if (!managedByWhiteTransition && Application.isMobilePlatform)
            {
                LovePlusDemoBootstrap.RequestMobilePortraitOrientation();
                Screen.autorotateToLandscapeLeft = prevAutoLeft;
                Screen.autorotateToLandscapeRight = prevAutoRight;
                Screen.autorotateToPortrait = prevAutoPortrait;
                Screen.autorotateToPortraitUpsideDown = prevAutoPortraitDown;
                Screen.orientation = (previous == ScreenOrientation.AutoRotation && prevAutoPortrait && !prevAutoLeft)
                    ? ScreenOrientation.Portrait
                    : previous;
            }
            if (overlayCanvas) Destroy(overlayCanvas.gameObject);
            if (ownedEventSystem) Destroy(ownedEventSystem.gameObject);
            if (owner) owner.enabled = true;
            picker?.Dispose();
            companion?.Dispose();
            view?.Dispose();
            sound?.Dispose();
            if (homeAudio) homeAudio.SetModeMuted(ScenarioAudioBus.BackgroundMusic, previousMusicMute);
        }
    }
}
