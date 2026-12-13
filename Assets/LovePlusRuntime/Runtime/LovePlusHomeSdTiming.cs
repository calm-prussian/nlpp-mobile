using System;

namespace LovePlus.Scenario
{
    /// <summary>Home's 180798 creates22fec8; its 22ff94 update multiplies milliseconds by0.03 at2300d0.</summary>
    public static class LovePlusHomeSdTiming
    {
        public const float FramesPerSecond = 30;
        public static float FrameAt(float seconds, float durationFrames, bool loop)
        {
            if (durationFrames <= 0) throw new ArgumentOutOfRangeException(nameof(durationFrames));
            var frames = Math.Max(0, seconds) * FramesPerSecond;
            return loop ? frames % durationFrames : Math.Min(frames, durationFrames);
        }
        // Legacy Home GLBs were baked at60, future exports use the native30.
        // Mapping original frames through the actual clip length supports both.
        public static float ClipSeconds(float frame, float durationFrames, float clipSeconds)
            => frame / durationFrames * clipSeconds;
    }
}
