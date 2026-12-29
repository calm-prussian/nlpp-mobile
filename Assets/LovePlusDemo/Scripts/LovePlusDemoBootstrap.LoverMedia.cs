using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverMediaPlayback loverMediaPlayback;
        private LovePlusMediaVideoPlayerUi loverMediaVideoPlayer;

        private void AddLoverMediaPlaybackButton(LovePlusLoverSharedStock stock, int item, Transform parent = null, Vector2? position = null, bool compact = false)
        {
            Button button = null;
            button = CreateSizedTextButton(parent ?? loverInventoryRoot.transform, "播放音乐", position ?? new Vector2(0, -75),
                new Vector2(160, compact ? 24 : 36), 11, () =>
            {
                if (loverMediaPlayback != null)
                {
                    StopLoverMediaPlayback();
                    button.GetComponentInChildren<Text>().text = "播放音乐";
                    return;
                }
                if (audioPresentation == null) return;
                var playback = CreateLoverMediaPlaybackController(stock);
                playback.Play(item);
                loverMediaPlayback = playback;
                button.GetComponentInChildren<Text>().text = "停止播放";
            }, buttonOwnsVisuals: true);
            button.name = "Inventory Media Play";
        }

        private LovePlusLoverMediaPlayback CreateLoverMediaPlaybackController(LovePlusLoverSharedStock stock) =>
            new LovePlusLoverMediaPlayback(
                stock,
                () => audioPresentation != null ? audioPresentation.ActiveBackgroundMusicSelector : null,
                selector => audioPresentation?.PlayHomeMusic(selector),
                milliseconds => audioPresentation?.Stop(ScenarioAudioBus.BackgroundMusic, new[] { milliseconds }));

        private void OpenLoverFilmPlayer(LovePlusLoverSharedStock stock, int item, string title, string description, string artworkKey)
        {
            // Close the item detail card first so the original Lyt_ItemPop01 DVD preview window
            // floats directly over the visible inventory list (CD&DVD tabs + rows), matching 3DS 0x26cd40.
            if (loverInventoryRoot != null)
                loverInventoryRoot.GetComponent<LovePlusInventoryPanelUi>()?.CloseDetail();
            StopLoverMediaPlayback();
            var hostParent = loverInventoryRoot != null ? loverInventoryRoot.transform : (safeAreaRoot ?? canvas?.transform);
            if (hostParent == null) return;
            var playback = CreateLoverMediaPlaybackController(stock);
            loverMediaPlayback = playback;
            loverMediaVideoPlayer = LovePlusMediaVideoPlayerUi.Show(
                hostParent,
                uiFont,
                playback,
                item,
                title,
                description,
                artworkKey,
                closedCallback: () =>
                {
                    loverMediaVideoPlayer = null;
                    loverMediaPlayback?.Dispose();
                    loverMediaPlayback = null;
                });
        }

        private void StopLoverMediaPlayback()
        {
            if (loverMediaVideoPlayer != null)
            {
                var activePlayer = loverMediaVideoPlayer;
                loverMediaVideoPlayer = null;
                activePlayer.Close();
            }
            loverMediaPlayback?.Dispose();
            loverMediaPlayback = null;
        }
    }
}
