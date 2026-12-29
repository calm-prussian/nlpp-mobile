using System.Collections;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private string ResolvePlayerMinigameInitials()
        {
            var profile = persistentSession?.StoryMode?.Profile;
            if (profile != null)
            {
                foreach (var candidate in new[] { profile.HandleName, profile.GivenName, profile.FamilyName })
                {
                    if (string.IsNullOrWhiteSpace(candidate)) continue;
                    foreach (var ch in candidate)
                        if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                            return LovePlusLoverMiniGameRecords.NormalizeInitials(candidate);
                }
            }
            return "YOU";
        }

        private int ResolveActiveLoverPersonality(int girlHint = -1)
        {
            var lover = persistentSession?.Progression?.LoverMode;
            if (lover?.IsActive == true && lover.CharacterType.HasValue)
                return Mathf.Clamp((int)lover.CharacterType.Value, 0, 4);
            return 0;
        }

        private int ResolveActiveLoverGirl()
        {
            var lover = persistentSession?.Progression?.LoverMode;
            return lover?.IsActive == true ? Mathf.Clamp(lover.GirlId, 0, 2) : 0;
        }

        private Experiments.PrismMobileHost OpenPrismDuelGame(int partnerGirl, Transform parent = null, bool testMode = false, bool managedWhiteTransition = false)
        {
            var host = new GameObject("Prism Duel");
            host.transform.SetParent(parent != null ? parent : transform, false);
            var duel = host.AddComponent<Experiments.PrismMobileHost>();
            if (managedWhiteTransition) duel.SetManagedByWhiteTransition();
            try
            {
                LovePlusCommittedFashionState outfit = null;
                if (!testMode && partnerGirl >= 0 && fashionPresentation != null)
                {
                    try { outfit = fashionPresentation.CaptureTwinOutfit((uint)partnerGirl); }
                    catch (System.Exception e) { Debug.LogWarning("Prism outfit: " + e.Message); }
                }
                var perf = startupPerformanceLibrary;
                var scan = startupContentScan?.Status == System.Threading.Tasks.TaskStatus.RanToCompletion
                    ? startupContentScan.Result : null;
                duel.SetPartnerContext(
                    testMode ? null : persistentSession?.ScenarioState,
                    ResolveActiveLoverGirl(),
                    partnerGirl,
                    ResolveActiveLoverPersonality(partnerGirl),
                    ResolvePlayerMinigameInitials(),
                    testMode,
                    () => MarkBrowsingViewFlagDirty("minigame-pazzle-recorded"),
                    outfit,
                    perf,
                    scan);
                duel.Open(canvas, uiFont, audioPresentation,
                    new Vector3(gameSettings?.BgmVolume ?? 1f, gameSettings?.SoundEffectVolume ?? 1f, gameSettings?.VoiceVolume ?? 1f));
                return duel;
            }
            catch
            {
                Destroy(host);
                throw;
            }
        }

        private Bee.TwinHost OpenArcadeGame(int girl, bool testMode = false, bool kungFu = false, bool managedWhiteTransition = false)
        {
            var host = new GameObject(kungFu ? "Kung Fu" : "Twin Flight");
            host.transform.SetParent(transform, false);
            var flight = host.AddComponent<Bee.TwinHost>();
            if (managedWhiteTransition) flight.SetManagedByWhiteTransition();
            try
            {
                if (testMode || (girl >= 0 && fashionPresentation != null))
                {
                    try
                    {
                        flight.SetDateOutfit(testMode ? null : fashionPresentation.CaptureTwinOutfit((uint)girl),
                            startupPerformanceLibrary, startupContentScan?.Status == System.Threading.Tasks.TaskStatus.RanToCompletion
                                ? startupContentScan.Result : null);
                    }
                    catch (System.Exception e) { Debug.LogWarning("Twin outfit: " + e.Message); }
                }
                flight.BindSaveState(
                    testMode ? null : persistentSession?.ScenarioState,
                    ResolveActiveLoverPersonality(girl),
                    ResolvePlayerMinigameInitials(),
                    () => MarkBrowsingViewFlagDirty(kungFu ? "minigame-kungfu-recorded" : "minigame-twinbee-recorded"));
                flight.Open(canvas, uiFont, audioPresentation,
                    new Vector3(gameSettings?.BgmVolume ?? 1f, gameSettings?.SoundEffectVolume ?? 1f, gameSettings?.VoiceVolume ?? 1f), girl, testMode, kungFu);
                return flight;
            }
            catch
            {
                Destroy(host);
                throw;
            }
        }

        private sealed class LplusMinigameWait : LovePlusLplusHomeSession.IMinigameWait
        {
            private readonly System.Func<bool> complete;
            private readonly System.Func<bool> failed;
            public LplusMinigameWait(System.Func<bool> complete, System.Func<bool> failed)
            {
                this.complete = complete;
                this.failed = failed;
            }
            public bool Complete => complete();
            public bool Failed => failed();
        }

        private LovePlusLplusHomeSession.IWait OpenLplusGame(uint kind)
        {
            var parent = lplusHomePanel.Root.transform;
            var girl = lplusHomeSession.Current.Girl;
            if (kind <= 2)
            {
                bool finished = false;
                bool failed = false;
                StartCoroutine(RunCompanionMinigameWithWhiteTransition(
                    (int)kind,
                    girl,
                    parent,
                    shouldContinue: () => lplusHomeSession != null && !lplusHomeSession.Complete,
                    onFinished: ok => { failed = !ok; finished = true; }));
                return new LplusMinigameWait(
                    () => finished && !failed ? true : (finished && ShowLplusGameOpenFailureNotice(parent)),
                    () => failed);
            }
            var overlay = CreateSolidPanel("Lplus Game Notice", parent, new Color(0f, 0f, 0f, 0.35f));
            LovePlusUiOverlayLayer.Apply(overlay);
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "Lplus Game Dialog", Vector2.zero);
            dialog.ShowAcknowledgement("暂时无法启动小游戏。", () => Destroy(overlay));
            return new LplusMinigameWait(() => overlay == null, () => true);
        }

        private GameObject lplusFailureNoticeOverlay;
        private bool ShowLplusGameOpenFailureNotice(Transform parent)
        {
            if (lplusFailureNoticeOverlay != null) return false;
            lplusFailureNoticeOverlay = CreateSolidPanel("Lplus Game Notice", parent, new Color(0f, 0f, 0f, 0.35f));
            LovePlusUiOverlayLayer.Apply(lplusFailureNoticeOverlay);
            var dialog = LovePlusInformationDialog.Create(lplusFailureNoticeOverlay.transform, uiFont, "Lplus Game Dialog", Vector2.zero);
            bool ack = false;
            dialog.ShowAcknowledgement("暂时无法启动小游戏。", () =>
            {
                ack = true;
                if (lplusFailureNoticeOverlay) Destroy(lplusFailureNoticeOverlay);
                lplusFailureNoticeOverlay = null;
            });
            return ack;
        }

        private static string DescribeMinigameTitleId(int id)
        {
            switch (id)
            {
                case 60: return "对战方块：单人通关";
                case 61: return "对战方块：50,000 分达成";
                case 62: return "对战方块：65,000 分大师";
                case 63: return "兵蜂＋：全关卡突破";
                case 64: return "兵蜂＋：450,000 分达成";
                case 65: return "兵蜂＋：600,000 分王牌";
                case 66: return "真功夫＋：单人通关";
                case 67: return "真功夫＋：击败隐藏高手少林";
                default: return "小游戏成就 #" + id;
            }
        }

        private void ShowPendingMinigameTitleNoticeIfAny(Transform dialogParent)
        {
            if (persistentSession?.ScenarioState == null || dialogParent == null) return;
            var rec = new LovePlusLoverMiniGameRecords(persistentSession.ScenarioState);
            if (!rec.IsAvailable) return;
            var granted = rec.DrainPendingTitleNotices();
            if (granted.Length == 0) return;

            MarkBrowsingViewFlagDirty("minigame-titles-noticed");
            bool unlockedLplusCoop = false;
            var sb = new System.Text.StringBuilder("解锁新实绩：\n");
            for (int i = 0; i < granted.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append("・").Append(DescribeMinigameTitleId(granted[i]));
                if (granted[i] == 60 || granted[i] == 63 || granted[i] == 66)
                    unlockedLplusCoop = true;
            }
            if (unlockedLplusCoop)
                sb.Append("\n（前往房间【我的数据】确认后，可在 L+ 模式邀请女友同玩）");

            var overlay = CreateSolidPanel("Minigame Title Notice", dialogParent, new Color(0f, 0f, 0f, 0.35f));
            LovePlusUiOverlayLayer.Apply(overlay);
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "Minigame Title Dialog", Vector2.zero);
            dialog.ShowAcknowledgement(sb.ToString(), () => { if (overlay) Destroy(overlay); });
        }

        private struct SavedMobileOrientationState
        {
            public ScreenOrientation Orientation;
            public bool AutoLeft, AutoRight, AutoPortrait, AutoPortraitDown;
        }

        private static SavedMobileOrientationState CaptureMobileOrientationState() =>
            new SavedMobileOrientationState
            {
                Orientation = Screen.orientation,
                AutoLeft = Screen.autorotateToLandscapeLeft,
                AutoRight = Screen.autorotateToLandscapeRight,
                AutoPortrait = Screen.autorotateToPortrait,
                AutoPortraitDown = Screen.autorotateToPortraitUpsideDown,
            };

        private static void InvokeAndroidOrientationMethod(string methodName, params object[] args)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (args == null || args.Length == 0)
                        activity?.Call(methodName);
                    else
                        activity?.Call(methodName, args);
                }
            }
            catch { /* non-GraphicsActivity fallback */ }
#endif
        }

        internal static void RequestMobileLandscapeOrientation(bool preferRight)
        {
            if (!Application.isMobilePlatform) return;
            InvokeAndroidOrientationMethod("requestLandscapeOrientation", preferRight);
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = preferRight ? ScreenOrientation.LandscapeRight : ScreenOrientation.LandscapeLeft;
        }

        internal static void RequestMobilePortraitOrientation()
        {
            if (!Application.isMobilePlatform) return;
            InvokeAndroidOrientationMethod("requestPortraitOrientation");
        }

        private static void SwitchMobileOrientationToLandscapeUnderWhite()
        {
            if (!Application.isMobilePlatform) return;
            bool preferRight = Screen.orientation == ScreenOrientation.LandscapeRight ||
                               Input.deviceOrientation == DeviceOrientation.LandscapeRight;
            RequestMobileLandscapeOrientation(preferRight);
        }

        private static void RestoreMobileOrientationToPortraitUnderWhite(SavedMobileOrientationState saved)
        {
            if (!Application.isMobilePlatform) return;
            RequestMobilePortraitOrientation();
            Screen.autorotateToLandscapeLeft = saved.AutoLeft;
            Screen.autorotateToLandscapeRight = saved.AutoRight;
            Screen.autorotateToPortrait = saved.AutoPortrait;
            Screen.autorotateToPortraitUpsideDown = saved.AutoPortraitDown;
            Screen.orientation = (saved.Orientation == ScreenOrientation.AutoRotation && saved.AutoPortrait && !saved.AutoLeft)
                ? ScreenOrientation.Portrait
                : (saved.Orientation == ScreenOrientation.LandscapeLeft || saved.Orientation == ScreenOrientation.LandscapeRight)
                    ? ScreenOrientation.Portrait
                    : saved.Orientation;
        }

        private static IEnumerator WaitForStableScreenOrientation(bool expectLandscape)
        {
            if (Application.isMobilePlatform)
            {
                float waitStart = Time.realtimeSinceStartup;
                bool retriedUserLandscape = false;
                float timeoutSeconds = expectLandscape ? 1.15f : 2.0f;
                while ((expectLandscape ? (Screen.width < Screen.height) : (Screen.width > Screen.height)) &&
                       Time.realtimeSinceStartup - waitStart < timeoutSeconds)
                {
                    if (expectLandscape && !retriedUserLandscape && Time.realtimeSinceStartup - waitStart >= 0.50f)
                    {
                        retriedUserLandscape = true;
                        InvokeAndroidOrientationMethod("requestUserLandscapeOrientation");
                        Screen.orientation = ScreenOrientation.LandscapeLeft;
                    }
                    yield return null;
                }
            }

            // Keep rendering pure white at full frame rate while waiting for resolution & safeArea insets
            // to remain 100% stationary across consecutive frames.
            int prevW = Screen.width, prevH = Screen.height;
            Rect prevSafe = Screen.safeArea;
            int stableFrames = 0;
            float settleElapsed = 0f;
            while (stableFrames < 10 || settleElapsed < 0.24f)
            {
                yield return null;
                settleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                Rect curSafe = Screen.safeArea;
                if (Screen.width == prevW && Screen.height == prevH &&
                    Mathf.Abs(curSafe.x - prevSafe.x) < 0.5f &&
                    Mathf.Abs(curSafe.y - prevSafe.y) < 0.5f &&
                    Mathf.Abs(curSafe.width - prevSafe.width) < 0.5f &&
                    Mathf.Abs(curSafe.height - prevSafe.height) < 0.5f)
                {
                    stableFrames++;
                }
                else
                {
                    prevW = Screen.width;
                    prevH = Screen.height;
                    prevSafe = curSafe;
                    stableFrames = 0;
                }
            }
        }

        private IEnumerator RunCompanionMinigameWithWhiteTransition(
            int kind,
            int partnerGirl,
            Transform hostParent,
            System.Func<bool> shouldContinue = null,
            System.Action<bool> onFinished = null)
        {
            var savedOrientation = CaptureMobileOrientationState();
            var entryOverlay = CreateRootWhiteTransitionOverlay(out var entryCover);
            Experiments.PrismMobileHost prism = null;
            Bee.TwinHost arcade = null;
            bool exitIntercepted = false;
            bool exitTransitionComplete = false;
            bool orientationRestored = false;

            try
            {
                // 1. Smoothly fade Portrait scene to 100% pure white BEFORE touching orientation or loading assets.
                const float fadeInDuration = 0.20f;
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (entryCover) entryCover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeInDuration));
                    yield return null;
                }
                if (entryCover) entryCover.color = Color.white;
                SetDebugFpsVisibleForMinigameTransition(false);
                yield return null;
                yield return null;

                // 2. Switch orientation to Landscape via Android JumpCut while main thread is unblocked and rendering pure white,
                // and wait until Landscape dimensions & insets are 100% stationary BEFORE loading minigame assets.
                SwitchMobileOrientationToLandscapeUnderWhite();
                yield return WaitForStableScreenOrientation(expectLandscape: true);

                bool HandleWhiteExit(System.Action closeHostImmediate)
                {
                    if (exitIntercepted) return true;
                    exitIntercepted = true;
                    orientationRestored = true;
                    StartCoroutine(ExitCompanionMinigameWithWhiteTransition(
                        closeHostImmediate,
                        savedOrientation,
                        () => exitTransitionComplete = true));
                    return true;
                }

                bool launchFailed = false;
                try
                {
                    if (kind == 0)
                    {
                        prism = OpenPrismDuelGame(partnerGirl, hostParent != null ? hostParent : transform, testMode: false, managedWhiteTransition: true);
                        prism.SetCustomExitHandler(HandleWhiteExit);
                    }
                    else
                    {
                        arcade = OpenArcadeGame(partnerGirl, kungFu: kind == 2, managedWhiteTransition: true);
                        if (hostParent != null) arcade.transform.SetParent(hostParent, false);
                        arcade.SetCustomExitHandler(HandleWhiteExit);
                    }
                }
                catch (System.Exception error)
                {
                    Debug.LogWarning("Companion minigame launch failed: " + error);
                    if (prism) Destroy(prism.gameObject);
                    if (arcade) Destroy(arcade.gameObject);
                    launchFailed = true;
                }

                if (launchFailed)
                {
                    RestoreMobileOrientationToPortraitUnderWhite(savedOrientation);
                    orientationRestored = true;
                    yield return WaitForStableScreenOrientation(expectLandscape: false);
                    SetDebugFpsVisibleForMinigameTransition(true);
                    if (entryOverlay) Destroy(entryOverlay);
                    entryOverlay = null;
                    onFinished?.Invoke(false);
                    yield break;
                }

                // 3. Render 4 full frames of the fully-loaded Landscape minigame underneath opaque pure white, then reveal.
                for (int f = 0; f < 4; f++) yield return null;

                const float revealDuration = 0.24f;
                elapsed = 0f;
                while (elapsed < revealDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (entryCover) entryCover.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(elapsed / revealDuration));
                    yield return null;
                }
            }
            finally
            {
                if (entryOverlay) Destroy(entryOverlay);
            }

            // 4. Run minigame session until closed or parent session aborts.
            while ((prism != null && !prism.Closed) || (arcade != null && !arcade.Closed))
            {
                if (shouldContinue != null && !shouldContinue())
                {
                    if (prism) Destroy(prism.gameObject);
                    if (arcade) Destroy(arcade.gameObject);
                    if (!orientationRestored)
                    {
                        RestoreMobileOrientationToPortraitUnderWhite(savedOrientation);
                        orientationRestored = true;
                    }
                    onFinished?.Invoke(true);
                    yield break;
                }
                yield return null;
            }

            // 5. If exit was intercepted by our white fade coroutine, wait until Portrait rotation & reveal finish.
            while (exitIntercepted && !exitTransitionComplete)
            {
                yield return null;
            }

            if (!orientationRestored)
            {
                RestoreMobileOrientationToPortraitUnderWhite(savedOrientation);
                yield return WaitForStableScreenOrientation(expectLandscape: false);
            }
            SetDebugFpsVisibleForMinigameTransition(true);

            onFinished?.Invoke(true);
        }

        private IEnumerator ExitCompanionMinigameWithWhiteTransition(
            System.Action closeHostImmediate,
            SavedMobileOrientationState savedOrientation,
            System.Action onComplete)
        {
            var exitOverlay = CreateRootWhiteTransitionOverlay(out var exitCover);
            try
            {
                const float fadeIn = 0.18f;
                float elapsed = 0f;
                while (elapsed < fadeIn)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (exitCover) exitCover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeIn));
                    yield return null;
                }
                if (exitCover) exitCover.color = Color.white;
                yield return null;
                yield return null;

                bool reenableCanvas = canvas != null && !canvas.enabled;
                closeHostImmediate?.Invoke();
                if (reenableCanvas && canvas != null) canvas.enabled = false;

                RestoreMobileOrientationToPortraitUnderWhite(savedOrientation);
                yield return WaitForStableScreenOrientation(expectLandscape: false);

                if (reenableCanvas && canvas != null) canvas.enabled = true;
                SetDebugFpsVisibleForMinigameTransition(true);
                for (int f = 0; f < 3; f++) yield return null;

                const float exitReveal = 0.24f;
                elapsed = 0f;
                while (elapsed < exitReveal)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (exitCover) exitCover.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(elapsed / exitReveal));
                    yield return null;
                }
            }
            finally
            {
                if (canvas != null && !canvas.enabled) canvas.enabled = true;
                if (exitOverlay) Destroy(exitOverlay);
                onComplete?.Invoke();
            }
        }

        private void ShowLoverMinigames()
        {
            StopLoverInventoryUi();
            HideLoverHome();
            loverInventoryRoot = CreateLoverRoomPage("Lover Minigames", "小游戏");
            var games = LovePlusLoverMiniGameMenu.Read(persistentSession.ScenarioState, out _);
            var names = new[] { "对战方块", "兵蜂", "功夫" };
            for (var index = 0; index < games.Count; index++)
            {
                var kind = games[index];
                var gameName = names[kind];
                var position = LovePlusOptionMenuItem.PatternedRowPosition(index, games.Count);
                    var button = LovePlusOptionMenuItem.CreatePatterned(loverInventoryRoot.transform, uiFont,
                    "Minigame " + kind, gameName, position, () =>
                    {
                        if (loverInventoryRoot != null && LovePlusMenuSlide.IsPlaying(loverInventoryRoot.transform)) return;
                        if (loverMinigameLaunching) return;
                        PlayUiSoundEffect(0x0100031au);
                        LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)loverInventoryRoot.transform,
                            () => StartCoroutine(LaunchLoverMinigameWithWhiteTransition(kind)));
                    });
                BindRoomSubmenuPressSound(button);
                if (persistentSession.ScenarioState.ReadBitFlag(LovePlusLoverMiniGameMenu.NewFlag(kind)) != 0)
                    AddText("New", button.transform, "NEW", 10, new Color(.9f, .3f, .45f), new Vector2(92, 16), new Vector2(36, 16), TextAnchor.MiddleCenter);
            }
            // Original 32f378 clears all three NEW flags upon presenting the list.
            var clearedAny = false;
            for (var kind = 0; kind < 3; kind++)
            {
                if (persistentSession.ScenarioState.ReadBitFlag(LovePlusLoverMiniGameMenu.NewFlag(kind)) != 0) clearedAny = true;
                persistentSession.ScenarioState.WriteBitFlag(LovePlusLoverMiniGameMenu.NewFlag(kind), 0);
            }
            if (clearedAny) MarkBrowsingViewFlagDirty("minigames-viewed");
            var back = LovePlusMyroomBackButton.Create(loverInventoryRoot.transform, uiFont, () =>
            {
                if (loverInventoryRoot != null && LovePlusMenuSlide.IsPlaying(loverInventoryRoot.transform)) return;
                PlayUiSoundEffect(0x0100031bu);
                LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)loverInventoryRoot.transform, () =>
                {
                    StopLoverInventoryUi();
                    ReturnToLoverHome();
                });
            });
            BindRoomSubmenuPressSound(back);
        }

        private bool loverMinigameLaunching;

        private void SetDebugFpsVisibleForMinigameTransition(bool visible)
        {
            if (debugFrameRate != null)
                debugFrameRate.gameObject.SetActive(visible && IsFpsOverlayEnabled);
        }

        private static GameObject CreateRootWhiteTransitionOverlay(out Image whiteCover)
        {
            var rootObj = new GameObject("Minigame White Transition", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var c = rootObj.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = short.MaxValue;
            var imgObj = new GameObject("Cover", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(rootObj.transform, false);
            var rt = imgObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            whiteCover = imgObj.GetComponent<Image>();
            whiteCover.color = new Color(1f, 1f, 1f, 0f);
            whiteCover.raycastTarget = true;
            return rootObj;
        }

        private IEnumerator LaunchLoverMinigameWithWhiteTransition(int kind)
        {
            if (loverMinigameLaunching) yield break;
            loverMinigameLaunching = true;

            var savedOrientation = CaptureMobileOrientationState();

            // Immediately hide the slid-up menu rows so LovePlusMenuSlide.Restore() never snaps them back on screen
            // while the white screen transition is fading in.
            if (loverInventoryRoot != null)
            {
                foreach (var item in loverInventoryRoot.GetComponentsInChildren<LovePlusOptionMenuItem>(true))
                    item.gameObject.SetActive(false);
            }

            var transitionRoot = CreateRootWhiteTransitionOverlay(out var cover);
            Experiments.PrismMobileHost prism = null;
            Bee.TwinHost arcade = null;
            try
            {
                // 1. Fade to pure white in Portrait right after the menu rows slid up.
                const float fadeInDuration = 0.20f;
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (cover) cover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeInDuration));
                    yield return null;
                }
                if (cover) cover.color = Color.white;

                // 2. Once 100% pure white, hide the Portrait Lover Minigames page and render 2 full pure-white frames.
                if (loverInventoryRoot != null) loverInventoryRoot.SetActive(false);
                SetDebugFpsVisibleForMinigameTransition(false);
                yield return null;
                yield return null;

                // 3. Switch Android orientation via instant JumpCut while Unity's main thread is unblocked and rendering pure white,
                // waiting until Landscape dimensions & insets are 100% settled BEFORE loading any heavy minigame assets!
                SwitchMobileOrientationToLandscapeUnderWhite();
                yield return WaitForStableScreenOrientation(expectLandscape: true);

                // 4. Now instantiate & load the minigame in an already-settled Landscape window under pure white.
                bool exitTriggered = false;
                bool TriggerExitWithWhiteTransition(System.Action closeHostImmediate)
                {
                    if (exitTriggered) return true;
                    exitTriggered = true;
                    StartCoroutine(ExitLoverMinigameWithWhiteTransition(closeHostImmediate, savedOrientation));
                    return true;
                }

                if (kind == 0)
                {
                    prism = OpenPrismDuelGame(-1, transform, testMode: false, managedWhiteTransition: true);
                    prism.SetCustomExitHandler(TriggerExitWithWhiteTransition);
                }
                else
                {
                    arcade = OpenArcadeGame(-1, kungFu: kind == 2, managedWhiteTransition: true);
                    arcade.SetCustomExitHandler(TriggerExitWithWhiteTransition);
                }

                // 5. Render 4 full frames of the fully-loaded Landscape minigame behind opaque pure white, then fade white out.
                for (int f = 0; f < 4; f++) yield return null;

                const float revealDuration = 0.24f;
                elapsed = 0f;
                while (elapsed < revealDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (cover) cover.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(elapsed / revealDuration));
                    yield return null;
                }
            }
            finally
            {
                if (transitionRoot) Destroy(transitionRoot);
                loverMinigameLaunching = false;
            }
        }

        private IEnumerator ExitLoverMinigameWithWhiteTransition(
            System.Action closeHostImmediate,
            SavedMobileOrientationState savedOrientation)
        {
            var exitOverlay = CreateRootWhiteTransitionOverlay(out var exitCover);
            try
            {
                // 1. Fade to 100% pure white WHILE STILL IN LANDSCAPE before touching orientation or closing the game.
                const float fadeIn = 0.18f;
                float elapsed = 0f;
                while (elapsed < fadeIn)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (exitCover) exitCover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeIn));
                    yield return null;
                }
                if (exitCover) exitCover.color = Color.white;
                yield return null;
                yield return null;

                // 2. Under 100% pure white: close minigame host (keeping Portrait canvas hidden until orientation completes),
                // trigger Android JumpCut switch back to Portrait, and wait at 60fps until Portrait dimensions are 100% steady.
                closeHostImmediate?.Invoke();
                if (canvas != null) canvas.enabled = false;

                RestoreMobileOrientationToPortraitUnderWhite(savedOrientation);
                yield return WaitForStableScreenOrientation(expectLandscape: false);

                // 3. Now that the window is 100% settled in Portrait, rebuild Lover Room Minigames UI under pure white.
                if (canvas != null) canvas.enabled = true;
                SetDebugFpsVisibleForMinigameTransition(true);
                ShowLoverMinigames();
                for (int f = 0; f < 3; f++) yield return null;

                // 4. Smoothly fade white out to reveal the steady Portrait Lover Room page.
                const float exitReveal = 0.24f;
                elapsed = 0f;
                while (elapsed < exitReveal)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (exitCover) exitCover.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(elapsed / exitReveal));
                    yield return null;
                }
            }
            finally
            {
                if (canvas != null && !canvas.enabled) canvas.enabled = true;
                if (exitOverlay) Destroy(exitOverlay);
            }
            if (loverInventoryRoot != null)
                ShowPendingMinigameTitleNoticeIfAny(loverInventoryRoot.transform);
        }

        private void BindRoomSubmenuPressSound(Button button) =>
            LovePlusButtonPressSound.Bind(button, () => PlayUiSoundEffect(0x01000319u));
    }
}
