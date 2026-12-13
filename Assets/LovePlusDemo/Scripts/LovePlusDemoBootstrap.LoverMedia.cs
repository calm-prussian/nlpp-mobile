using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverMediaPlayback loverMediaPlayback;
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
                var playback = new LovePlusLoverMediaPlayback(stock,
                    () => audioPresentation.ActiveBackgroundMusicSelector,
                    selector => audioPresentation.PlayHomeMusic(selector),
                    milliseconds => audioPresentation.Stop(ScenarioAudioBus.BackgroundMusic, new[] { milliseconds }));
                playback.Play(item);
                loverMediaPlayback = playback;
                button.GetComponentInChildren<Text>().text = "停止播放";
            }, buttonOwnsVisuals: true);
            button.name = "Inventory Media Play";
        }
        private void StopLoverMediaPlayback()
        {
            loverMediaPlayback?.Dispose();
            loverMediaPlayback = null;
        }
    }
}
