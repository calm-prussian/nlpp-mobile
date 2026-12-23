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
        int lastScreenW, lastScreenH;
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
                var esObj = new GameObject("PrismMobileEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                esObj.transform.SetParent(transform, false);
                ownedEventSystem = esObj.GetComponent<EventSystem>();
            }
            else
            {
                EventSystem.current.enabled = true;
            }

            var canvasObj = new GameObject("PrismMobileOverlayCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObj.transform.SetParent(transform, false);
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
                    if (view != null && view.HandleTopExitClick()) Close();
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
            if (overlayCanvas == null) return;
            if (view == null || !readyOrientation || !view.IsLandscapePlayView || picking || picker != null)
            {
                SetAllOverlayButtonsActive(false);
                return;
            }

            float sw = Mathf.Max(1f, Screen.width);
            float sh = Mathf.Max(1f, Screen.height);
            float halfCanvasW = 240f * (sw / sh) * 0.5f;
            float pxTo240 = 240f / sh;
            Rect sa = Screen.safeArea;
            if (sa.width < 1f || sa.height < 1f) sa = new Rect(0, 0, sw, sh);
            float safeLeftInset = sa.xMin * pxTo240;
            float safeRightInset = (sw - sa.xMax) * pxTo240;
            float viewHalfW = view.LandscapeViewWidth240 * 0.5f;
            const float topY = 92f;

            float RailX(bool rightSide, float btnW)
            {
                if (!rightSide)
                {
                    float railOuter = -halfCanvasW + safeLeftInset;
                    float maxCenter = -viewHalfW - btnW * 0.5f - 2f;
                    float minCenter = -halfCanvasW + btnW * 0.5f + 2f;
                    float ideal = (railOuter + (-viewHalfW)) * 0.5f;
                    return Mathf.Clamp(ideal, minCenter, Mathf.Max(minCenter, maxCenter));
                }
                else
                {
                    float railOuter = halfCanvasW - safeRightInset;
                    float minCenter = viewHalfW + btnW * 0.5f + 2f;
                    float maxCenter = halfCanvasW - btnW * 0.5f - 2f;
                    float ideal = (viewHalfW + railOuter) * 0.5f;
                    return Mathf.Clamp(ideal, Mathf.Min(minCenter, maxCenter), maxCenter);
                }
            }

            bool showExit = view.ShowTopExitButton;
            exitButton.gameObject.SetActive(showExit);
            if (showExit)
            {
                if (exitButton.Label != null && exitButton.Label.text != view.TopExitLabel)
                    exitButton.Label.text = view.TopExitLabel;
                var rt = (RectTransform)exitButton.transform;
                rt.anchoredPosition = new Vector2(RailX(false, rt.sizeDelta.x), topY);
            }

            float rightCursorY = topY;
            bool showSwitch = view.ShowSwitchRosterButton;
            switchButton.gameObject.SetActive(showSwitch);
            if (showSwitch)
            {
                var rt = (RectTransform)switchButton.transform;
                rt.anchoredPosition = new Vector2(RailX(true, rt.sizeDelta.x), rightCursorY);
                rightCursorY -= 32f;
            }

            bool showPause = view.ShowPauseButton;
            pauseButton.gameObject.SetActive(showPause);
            if (showPause)
            {
                var rt = (RectTransform)pauseButton.transform;
                if (view.PartnerMode)
                    rt.anchoredPosition = new Vector2(RailX(false, rt.sizeDelta.x), topY - 32f);
                else
                {
                    rt.anchoredPosition = new Vector2(RailX(true, rt.sizeDelta.x), rightCursorY);
                    rightCursorY -= 32f;
                }
            }

            bool showShiori = view.ShowShioriButton;
            shioriButton.gameObject.SetActive(showShiori);
            if (showShiori)
            {
                shioriButton.Selected = view.ShioriSelected;
                var rt = (RectTransform)shioriButton.transform;
                if (view.PartnerMode)
                    rt.anchoredPosition = new Vector2(RailX(false, rt.sizeDelta.x), topY - (showPause ? 64f : 32f));
                else
                {
                    rt.anchoredPosition = new Vector2(RailX(true, rt.sizeDelta.x), rightCursorY);
                    rightCursorY -= 32f;
                }
            }

            bool showPastel = view.ShowPastelButton;
            pastelButton.gameObject.SetActive(showPastel);
            if (showPastel)
            {
                pastelButton.Selected = view.PastelSelected;
                var rt = (RectTransform)pastelButton.transform;
                if (view.PartnerMode)
                    rt.anchoredPosition = new Vector2(RailX(false, rt.sizeDelta.x), topY - ((showPause ? 32f : 0f) + (showShiori ? 32f : 0f) + 32f));
                else
                    rt.anchoredPosition = new Vector2(RailX(true, rt.sizeDelta.x), rightCursorY);
            }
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
            transitionFade = 1f;
            ApplyOrientation();
            Load(initialZip);
        }

        void ApplyOrientation()
        {
            transitionFade = 1f;
            if (!Application.isMobilePlatform) return;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            if (Screen.orientation != ScreenOrientation.LandscapeLeft && Screen.orientation != ScreenOrientation.LandscapeRight)
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            Screen.orientation = ScreenOrientation.AutoRotation;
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

        void Update()
        {
            if (picking || picker != null) { UpdateOverlayUi(false); return; }
            if (Input.GetKeyDown(KeyCode.Escape) && (view == null || view.Back())) { Close(); return; }
            if (view == null) { UpdateOverlayUi(false); return; }
            if (view.RequestTestReload)
            {
                view.RequestTestReload = false;
                partner = view.PartnerMode ? (partner >= 0 ? partner : activeHeroine) : -1;
                SyncCompanionMode();
            }
            bool readyOrientation = Screen.width >= Screen.height || !Application.isMobilePlatform;
            UpdateOverlayUi(readyOrientation);
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                lastScreenW = Screen.width;
                lastScreenH = Screen.height;
                transitionFade = 1f;
            }
            if (!readyOrientation) { transitionFade = 1f; return; }
            if (transitionFade > 0f) transitionFade = Mathf.Max(0f, transitionFade - Time.unscaledDeltaTime / .22f);
            companion?.UpdateFrame();
            sound.Update();
            view.Touch();
            view.Tick();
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
                bool readyOrientation = view != null && (view.PartnerMode
                    ? (Screen.height >= Screen.width || !Application.isMobilePlatform)
                    : (Screen.width >= Screen.height || !Application.isMobilePlatform));
                if (view != null && readyOrientation)
                {
                    if (view.DrawMobile(safe)) Close();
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
                float k = Mathf.Min(safe.width / 480, safe.height / 240);
                GUI.matrix = Matrix4x4.TRS(safe.center, Quaternion.identity, new Vector3(k, k, 1));
                var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, alignment = TextAnchor.MiddleCenter };
                GUI.Label(new Rect(-240, -90, 480, 48), view != null ? (view.PartnerMode ? "请竖屏游玩" : "请横屏游玩") : message ?? "首次游玩请选择 PrismDuel-OGG.zip", style);
                style = new GUIStyle(GUI.skin.button) { font = font, fontSize = 17 };
                if (!picking && picker == null && view == null && GUI.Button(new Rect(-110, -28, 220, 48), "选择资源包", style)) Import();
                if (!picking && picker == null && GUI.Button(new Rect(-110, 36, 220, 48), "返回", style)) Close();
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        void Close() { enabled = false; Destroy(gameObject); }
        void OnDisable()
        {
            if (closed) return;
            closed = true;
            if (Application.isMobilePlatform)
            {
                Screen.autorotateToLandscapeLeft = prevAutoLeft;
                Screen.autorotateToLandscapeRight = prevAutoRight;
                Screen.autorotateToPortrait = prevAutoPortrait;
                Screen.autorotateToPortraitUpsideDown = prevAutoPortraitDown;
                Screen.orientation = previous;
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
