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
            GameObject game = null;
            var parent = lplusHomePanel.Root.transform;
            var girl = lplusHomeSession.Current.Girl;
            try
            {
                if (kind == 0)
                {
                    game = OpenPrismDuelGame(girl, parent, testMode: false).gameObject;
                }
                else if (kind == 1 || kind == 2)
                {
                    game = OpenArcadeGame(girl, kungFu: kind == 2).gameObject;
                    game.transform.SetParent(parent, false);
                }
                if (game != null) return new LplusWait(() => game == null);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("LOVEPLUS_LPLUS_GAME_OPEN_FAILED kind=" + kind + " " + error);
                if (game != null) Destroy(game);
            }
            var overlay = CreateSolidPanel("Lplus Game Notice", parent, new Color(0f, 0f, 0f, 0.35f));
            LovePlusUiOverlayLayer.Apply(overlay);
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "Lplus Game Dialog", Vector2.zero);
            dialog.ShowAcknowledgement("暂时无法启动小游戏。", () => Destroy(overlay));
            return new LplusWait(() => overlay == null);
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
                        PlayUiSoundEffect(0x0100031au);
                        if (kind == 0)
                        {
                            OpenPrismDuelGame(-1, loverInventoryRoot.transform, testMode: false);
                            return;
                        }
                        OpenArcadeGame(-1, kungFu: kind == 2);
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

        private void BindRoomSubmenuPressSound(Button button) =>
            LovePlusButtonPressSound.Bind(button, () => PlayUiSoundEffect(0x01000319u));
    }
}
