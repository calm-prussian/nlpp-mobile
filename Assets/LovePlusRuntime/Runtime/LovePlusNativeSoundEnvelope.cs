using System;

namespace LovePlus.Scenario
{
    // SDK655bdc/65590c/656248 write independent linear faders;655504
    // multiplies their sampled values. This type owns one such fader only.
    public sealed class LovePlusNativeSoundEnvelope
    {
        public float From { get; private set; } = 1f;
        public float Target { get; private set; } = 1f;
        public int Frames { get; private set; }

        public float AtFrame(int elapsed)
        {
            elapsed = Math.Max(0, elapsed);
            if (elapsed >= Frames) return Target;
            // Keep the retail float operation order, including the division
            // before addition; a reassociated fraction differs by one ULP.
            var delta = (float)(Target - From);
            var weighted = (float)(delta * elapsed);
            var divided = (float)(weighted / Frames);
            return (float)(divided + From);
        }

        public void BeginFadeIn(int frames)
        {
            From = 0f; Target = 1f; Frames = frames;
        }

        public void Retarget(float target, int frames, int elapsed)
        {
            From = AtFrame(elapsed);
            Target = target >= 0f ? target : 0f;
            Frames = frames;
        }

        public int BeginRelease(int frames, int elapsed)
        {
            var current = AtFrame(elapsed);
            From = current; Target = 0f;
            // Native zero-frame stop retires the voice immediately. Its old
            // fader record is no longer rendered; expose silence to the host.
            Frames = frames == 0 ? 0 : (int)(float)(current * frames);
            return Frames;
        }
    }
}
