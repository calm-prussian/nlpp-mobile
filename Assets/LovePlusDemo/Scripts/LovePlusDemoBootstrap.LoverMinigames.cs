using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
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
            try
            {
                if (kind == 0)
                {
                    game = new GameObject("Prism Duel");
                    game.transform.SetParent(parent, false);
                    game.AddComponent<Experiments.PrismMobileHost>().Open(canvas, uiFont, audioPresentation,
                        new Vector3(gameSettings?.BgmVolume ?? 1f, gameSettings?.SoundEffectVolume ?? 1f, gameSettings?.VoiceVolume ?? 1f));
                }
                if (kind == 1 || kind == 2)
                {
                    game = OpenArcadeGame(lplusHomeSession.Current.Girl, kungFu: kind == 2).gameObject;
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
                var position = LovePlusOptionMenuItem.PatternedRowPosition(index, games.Count + 1);
                var button = LovePlusOptionMenuItem.CreatePatterned(loverInventoryRoot.transform, uiFont,
                    "Minigame " + kind, gameName, position, () =>
                    {
                        if (loverInventoryRoot != null && LovePlusMenuSlide.IsPlaying(loverInventoryRoot.transform)) return;
                        PlayUiSoundEffect(0x0100031au);
                        if (kind == 0)
                        {
                            var host = new GameObject("Prism Duel");
                            host.transform.SetParent(loverInventoryRoot.transform, false);
                            host.AddComponent<Experiments.PrismMobileHost>().Open(canvas, uiFont, audioPresentation,
                                new Vector3(gameSettings?.BgmVolume ?? 1f, gameSettings?.SoundEffectVolume ?? 1f, gameSettings?.VoiceVolume ?? 1f));
                            return;
                        }
                        if (kind == 1 || kind == 2) OpenArcadeGame(-1, kungFu: kind == 2);
                        else ShowLoverMinigameUnavailableDialog(gameName);
                    });
                BindRoomSubmenuPressSound(button);
                if (persistentSession.ScenarioState.ReadBitFlag(LovePlusLoverMiniGameMenu.NewFlag(kind)) != 0)
                    AddText("New", button.transform, "NEW", 10, new Color(.9f, .3f, .45f), new Vector2(92, 16), new Vector2(36, 16), TextAnchor.MiddleCenter);
            }
            var more = LovePlusOptionMenuItem.CreatePatterned(loverInventoryRoot.transform, uiFont,
                "More Games", "更多游戏", LovePlusOptionMenuItem.PatternedRowPosition(games.Count, games.Count + 1),
                () =>
                {
                    if (loverInventoryRoot != null && !LovePlusMenuSlide.IsPlaying(loverInventoryRoot.transform))
                        OpenCasualRoom();
                });
            BindRoomSubmenuPressSound(more);
            // Original32f378 clears all three NEW flags upon presenting the list.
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

        private void ShowLoverMinigameUnavailableDialog(string gameName)
        {
            if (loverInventoryRoot == null) return;
            var existing = loverInventoryRoot.transform.Find("Minigame Notice Overlay");
            if (existing != null) Destroy(existing.gameObject);
            var overlay = CreateSolidPanel("Minigame Notice Overlay", loverInventoryRoot.transform, new Color(0f, 0f, 0f, 0.35f));
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "Minigame Notice Dialog", Vector2.zero);
            dialog.ShowAcknowledgement("「" + gameName + "」小游戏暂未开放。", () =>
            {
                PlayUiSoundEffect(0x0100031au);
                if (overlay != null) Destroy(overlay);
            });
            overlay.transform.SetAsLastSibling();
        }

        private void BindRoomSubmenuPressSound(Button button) =>
            LovePlusButtonPressSound.Bind(button, () => PlayUiSoundEffect(0x01000319u));
    }
}
