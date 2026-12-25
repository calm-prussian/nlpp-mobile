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

        private Experiments.PrismMobileHost OpenPrismDuelGame(int partnerGirl, Transform parent = null, bool testMode = false)
        {
            var host = new GameObject("Prism Duel");
            host.transform.SetParent(parent != null ? parent : transform, false);
            var duel = host.AddComponent<Experiments.PrismMobileHost>();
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

        private Bee.TwinHost OpenArcadeGame(int girl, bool testMode = false, bool kungFu = false)
        {
            var host = new GameObject(kungFu ? "Kung Fu" : "Twin Flight");
            host.transform.SetParent(transform, false);
            var flight = host.AddComponent<Bee.TwinHost>();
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
                return new LplusWait(() => finished && !failed ? true : (finished && ShowLplusGameOpenFailureNotice(parent)));
            }
            var overlay = CreateSolidPanel("Lplus Game Notice", parent, new Color(0f, 0f, 0f, 0.35f));
            LovePlusUiOverlayLayer.Apply(overlay);
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "Lplus Game Dialog", Vector2.zero);
            dialog.ShowAcknowledgement("暂时无法启动小游戏。", () => Destroy(overlay));
            return new LplusWait(() => overlay == null);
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

        private IEnumerator RunCompanionMinigameWithWhiteTransition(
            int kind,
            int partnerGirl,
            Transform hostParent,
            System.Func<bool> shouldContinue = null,
            System.Action<bool> onFinished = null)
        {
            var entryOverlay = CreateRootWhiteTransitionOverlay(out var entryCover);
            Experiments.PrismMobileHost prism = null;
            Bee.TwinHost arcade = null;
            bool exitIntercepted = false;
            bool exitTransitionComplete = false;

            try
            {
                // 1. Smoothly fade Portrait scene to 100% pure white before rotating or loading minigame assets.
                const float fadeInDuration = 0.22f;
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (entryCover) entryCover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeInDuration));
                    yield return null;
                }
                if (entryCover) entryCover.color = Color.white;
                yield return null;
                yield return null;

                bool HandleWhiteExit(System.Action closeHostImmediate)
                {
                    if (exitIntercepted) return true;
                    exitIntercepted = true;
                    StartCoroutine(ExitCompanionMinigameWithWhiteTransition(closeHostImmediate, () => exitTransitionComplete = true));
                    return true;
                }

                try
                {
                    if (kind == 0)
                    {
                        prism = OpenPrismDuelGame(partnerGirl, hostParent != null ? hostParent : transform, testMode: false);
                        prism.SuppressEntryFade();
                        prism.SetCustomExitHandler(HandleWhiteExit);
                    }
                    else
                    {
                        arcade = OpenArcadeGame(partnerGirl, kungFu: kind == 2);
                        if (hostParent != null) arcade.transform.SetParent(hostParent, false);
                        arcade.SuppressEntryFade();
                        arcade.SetCustomExitHandler(HandleWhiteExit);
                    }
                }
                catch (System.Exception error)
                {
                    Debug.LogWarning("Companion minigame launch failed: " + error);
                    if (prism) Destroy(prism.gameObject);
                    if (arcade) Destroy(arcade.gameObject);
                    if (entryOverlay) Destroy(entryOverlay);
                    entryOverlay = null;
                    onFinished?.Invoke(false);
                    yield break;
                }

                // 2. Wait under opaque pure white until Android switches dimensions to Landscape.
                float waitStart = Time.realtimeSinceStartup;
                while (Application.isMobilePlatform && Screen.width < Screen.height &&
                       Time.realtimeSinceStartup - waitStart < 3.0f)
                {
                    yield return null;
                }

                float settleElapsed = 0f;
                int settleFrames = 0;
                while (settleElapsed < 0.45f || settleFrames < 8)
                {
                    settleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    settleFrames++;
                    yield return null;
                }

                // 3. Fade out pure white to reveal the steady Landscape minigame.
                const float revealDuration = 0.26f;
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

            onFinished?.Invoke(true);
        }

        private IEnumerator ExitCompanionMinigameWithWhiteTransition(System.Action closeHostImmediate, System.Action onComplete)
        {
            var exitOverlay = CreateRootWhiteTransitionOverlay(out var exitCover);
            try
            {
                const float fadeIn = 0.20f;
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

                closeHostImmediate?.Invoke();

                float waitPortrait = Time.realtimeSinceStartup;
                while (Application.isMobilePlatform && Screen.width > Screen.height &&
                       Time.realtimeSinceStartup - waitPortrait < 3.0f)
                {
                    yield return null;
                }

                float settleElapsed = 0f;
                int settleFrames = 0;
                while (settleElapsed < 0.45f || settleFrames < 8)
                {
                    settleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    settleFrames++;
                    yield return null;
                }

                const float exitReveal = 0.26f;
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

        private static GameObject CreateRootWhiteTransitionOverlay(out Image whiteCover)
        {
            var rootObj = new GameObject("Minigame White Transition", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var c = rootObj.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32765;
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
                const float fadeInDuration = 0.22f;
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    if (cover) cover.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / fadeInDuration));
                    yield return null;
                }
                if (cover) cover.color = Color.white;

                // 2. Once 100% pure white, hide the Lover Minigames page and render 2 full pure-white frames
                // BEFORE main-thread asset loading or Android screen rotation begins.
                if (loverInventoryRoot != null) loverInventoryRoot.SetActive(false);
                yield return null;
                yield return null;

                // 3. Launch the minigame under full white coverage and wire its Exit handler so exiting ALSO
                // fades to full white BEFORE closing/rotating back to Portrait!
                bool TriggerExitWithWhiteTransition(System.Action closeHostImmediate)
                {
                    StartCoroutine(ExitLoverMinigameWithWhiteTransition(closeHostImmediate));
                    return true;
                }

                if (kind == 0)
                {
                    prism = OpenPrismDuelGame(-1, transform, testMode: false);
                    prism.SuppressEntryFade();
                    prism.SetCustomExitHandler(TriggerExitWithWhiteTransition);
                }
                else
                {
                    arcade = OpenArcadeGame(-1, kungFu: kind == 2);
                    arcade.SuppressEntryFade();
                    arcade.SetCustomExitHandler(TriggerExitWithWhiteTransition);
                }

                // 4. Wait under opaque pure white until Android switches dimensions to Landscape (measured AFTER loading!).
                float waitStart = Time.realtimeSinceStartup;
                while (Application.isMobilePlatform && Screen.width < Screen.height &&
                       Time.realtimeSinceStartup - waitStart < 3.0f)
                {
                    yield return null;
                }

                // 5. Hold opaque pure white across Android WindowManager's ~380ms OS rotation animation
                // plus steady 60fps landscape frames so the minigame is 100% settled before white fades out!
                float settleElapsed = 0f;
                int settleFrames = 0;
                while (settleElapsed < 0.45f || settleFrames < 8)
                {
                    settleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    settleFrames++;
                    yield return null;
                }

                // 6. Smoothly fade white out to reveal the completely ready landscape minigame.
                const float revealDuration = 0.26f;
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

        private IEnumerator ExitLoverMinigameWithWhiteTransition(System.Action closeHostImmediate)
        {
            var exitOverlay = CreateRootWhiteTransitionOverlay(out var exitCover);
            try
            {
                // 1. Fade to 100% pure white WHILE STILL IN LANDSCAPE before touching orientation or closing the game.
                const float fadeIn = 0.20f;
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

                // 2. Under 100% pure white: close minigame, rotate back to Portrait, and rebuild the Lover Room Minigames page.
                closeHostImmediate?.Invoke();
                ShowLoverMinigames();

                // 3. Wait under opaque pure white until Android reaches Portrait dimensions.
                float waitPortrait = Time.realtimeSinceStartup;
                while (Application.isMobilePlatform && Screen.width > Screen.height &&
                       Time.realtimeSinceStartup - waitPortrait < 3.0f)
                {
                    yield return null;
                }

                // 4. Hold opaque pure white across Android's OS rotation animation & UGUI layout rebuild until 100% steady.
                float settleElapsed = 0f;
                int settleFrames = 0;
                while (settleElapsed < 0.45f || settleFrames < 8)
                {
                    settleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                    settleFrames++;
                    yield return null;
                }

                // 5. Smoothly fade white out to reveal the steady Portrait Lover Room page.
                const float exitReveal = 0.26f;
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
                if (exitOverlay) Destroy(exitOverlay);
            }
            if (loverInventoryRoot != null)
                ShowPendingMinigameTitleNoticeIfAny(loverInventoryRoot.transform);
        }

        private void BindRoomSubmenuPressSound(Button button) =>
            LovePlusButtonPressSound.Bind(button, () => PlayUiSoundEffect(0x01000319u));
    }
}
