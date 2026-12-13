using System;

namespace LovePlus.Scenario
{
    // Original manager +588..5a0; volume/query are transient audio state.
    public sealed class LovePlusNativeBackgroundMusic
    {
        private const byte DefaultDuckPercent = 75;
        private ILovePlusNativeSoundEffectPlayback playback;
        private Func<ILovePlusNativeSoundEffectPlayback> createPlayback;
        public uint Selector { get; private set; } = uint.MaxValue;
        public long Handle { get; private set; } = -1;
        public byte Volume { get; private set; }
        public bool DuckEnabled { get; set; } = true;
        public byte DuckPercent { get; set; } = DefaultDuckPercent;
        public bool Ducked { get; private set; }
        public bool AutoRestart { get; private set; }
        public bool HasHandle => Handle != -1;
        public bool Keeps(uint selector, bool keep) => HasHandle && keep && Selector == selector;
        private float BaseGain => Volume * .007874016f;
        private float DuckedGain => BaseGain * (unchecked((sbyte)DuckPercent) * .01f);

        public long Start(uint selector, uint fade, bool keep, int volume, bool autoRestart,
            Func<ILovePlusNativeSoundEffectPlayback> create)
        {
            if (create == null) return -1;
            if (Keeps(selector, keep)) return Handle;
            if (HasHandle) playback.Stop(Handle, 12);
            createPlayback = create; playback = create();
            Handle = playback.Start(LovePlusNativeSoundEffectPool.FadeFrames(fade));
            Volume = (byte)Math.Max(0, Math.Min(127, volume));
            if (Volume < 127) playback.SetVolume(Handle, BaseGain, 0);
            Selector = selector; AutoRestart = autoRestart;
            return Handle;
        }

        public void SetVolume(int volume, uint milliseconds)
        {
            if (!HasHandle) return;
            Volume = (byte)Math.Max(0, Math.Min(127, volume));
            playback.SetVolume(Handle, Ducked && unchecked((sbyte)DuckPercent) < 100 ? DuckedGain : BaseGain,
                LovePlusNativeSoundEffectPool.FadeFrames(milliseconds));
        }

        public void Stop(uint milliseconds)
        {
            if (!HasHandle) return;
            playback.Stop(Handle, LovePlusNativeSoundEffectPool.FadeFrames(milliseconds));
            Handle = -1; Selector = uint.MaxValue; Volume = 0;
        }

        public void VoiceStarted()
        {
            if (!DuckEnabled || unchecked((sbyte)DuckPercent) >= 100 || Ducked || !HasHandle) return;
            Ducked = true; playback.SetVolume(Handle, DuckedGain, 6);
        }

        public void ObserveVoiceActivity(bool active)
        {
            if (!Ducked || active || !HasHandle) return;
            Ducked = false; playback.SetVolume(Handle, BaseGain, 6);
        }

        public void TickPlayback()
        {
            if (!HasHandle || playback.IsPlaying(Handle)) return;
            if (!AutoRestart) { Handle = -1; Selector = uint.MaxValue; return; }
            playback = createPlayback(); Handle = playback.Start(0);
            // Original restart does not reapply the stored volume or duck gain.
        }

        // 6d8bb0 initializes a new sound work owner. Scene retirement only
        // clears playback and must leave the current configuration intact.
        internal void Initialize()
        {
            Reset();
            DuckEnabled = true;
            DuckPercent = DefaultDuckPercent;
        }

        public void Reset()
        {
            playback = null; createPlayback = null;
            Selector = uint.MaxValue; Handle = -1; Volume = 0; Ducked = AutoRestart = false;
        }
    }
}
