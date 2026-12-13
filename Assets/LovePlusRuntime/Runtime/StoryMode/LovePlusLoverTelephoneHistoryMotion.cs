using System;

namespace LovePlus.Scenario
{
    public enum LovePlusLoverTelephoneHistoryMotionKind { Enter, Return, Play }

    /// <summary>29a23c/299974/299844 call-history motion in native UI frames.</summary>
    public static class LovePlusLoverTelephoneHistoryMotion
    {
        public const uint DurationFrames = 2;
        public const double FramesPerSecond = 60;

        public readonly struct Sample
        {
            public readonly float X, Scale;
            public readonly byte Alpha;
            public readonly bool Complete;
            internal Sample(float x, float scale, byte alpha, bool complete)
            { X = x; Scale = scale; Alpha = alpha; Complete = complete; }
        }

        public static Sample Read(LovePlusLoverTelephoneHistoryMotionKind kind, uint frame)
        {
            if (kind < LovePlusLoverTelephoneHistoryMotionKind.Enter || kind > LovePlusLoverTelephoneHistoryMotionKind.Play)
                throw new ArgumentOutOfRangeException(nameof(kind));
            var complete = frame >= DurationFrames;
            var weight = complete ? 1f : (float)Math.Sin(frame * Math.PI / (2 * DurationFrames));
            var entering = kind == LovePlusLoverTelephoneHistoryMotionKind.Enter;
            var opacity = entering ? weight : 1f - weight;
            var offset = kind == LovePlusLoverTelephoneHistoryMotionKind.Play ? 0f :
                400f * (entering ? 1f - weight : weight);
            return new Sample(offset, kind == LovePlusLoverTelephoneHistoryMotionKind.Play ? opacity : 1f,
                (byte)(255f * opacity), complete);
        }
    }
}
