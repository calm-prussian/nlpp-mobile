using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed partial class UnityScenarioAudioSink
    {
        private readonly LovePlusNativeBackgroundMusic backgroundMusic = new LovePlusNativeBackgroundMusic();
        private UnityScenarioVoicePlayback bgmVoiceOwner;
        public LovePlusNativeBackgroundMusic BackgroundMusic => backgroundMusic;
        public uint CurrentBackgroundMusicVolume => backgroundMusic.Volume;

        private void BindBackgroundMusicVoice(AudioSource source)
        {
            if (bgmVoiceOwner != null)
            {
                bgmVoiceOwner.NativeVoiceStarted -= backgroundMusic.VoiceStarted;
                bgmVoiceOwner.NativeVoicePolled -= backgroundMusic.ObserveVoiceActivity;
            }
            bgmVoiceOwner = UnityScenarioVoicePlayback.GetOrCreate(source);
            if (bgmVoiceOwner != null)
            {
                bgmVoiceOwner.NativeVoiceStarted += backgroundMusic.VoiceStarted;
                bgmVoiceOwner.NativeVoicePolled += backgroundMusic.ObserveVoiceActivity;
            }
        }
    }
}
