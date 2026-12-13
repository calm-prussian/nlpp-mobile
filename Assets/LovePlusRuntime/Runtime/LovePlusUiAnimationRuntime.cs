using System;

namespace LovePlus.UiAnimation
{
    public static class LovePlusUiAnimationEvaluator
    {
        public static float Evaluate(LovePlusBclanChannel channel, float frame)
        {
            if (channel?.keyframes == null || channel.keyframes.Length == 0)
            {
                throw new ArgumentException("An animation channel needs at least one keyframe.", nameof(channel));
            }
            var keys = channel.keyframes;
            if (frame <= keys[0].frame)
            {
                return LastValueAtFrame(keys, keys[0].frame);
            }
            for (var index = 0; index < keys.Length - 1; index++)
            {
                var left = keys[index];
                var right = keys[index + 1];
                if (frame == right.frame)
                {
                    return LastValueAtFrame(keys, frame);
                }
                if (frame < right.frame)
                {
                    if (right.frame <= left.frame || channel.curve_name == "Step" ||
                        channel.curve_name == "Constant")
                    {
                        return left.value;
                    }
                    if (channel.curve_name != "Hermite")
                    {
                        throw new NotSupportedException("Unsupported BCLAN curve: " + channel.curve_name);
                    }
                    var span = right.frame - left.frame;
                    var t = (frame - left.frame) / span;
                    var t2 = t * t;
                    var t3 = t2 * t;
                    var h00 = 2f * t3 - 3f * t2 + 1f;
                    var h10 = t3 - 2f * t2 + t;
                    var h01 = -2f * t3 + 3f * t2;
                    var h11 = t3 - t2;
                    return h00 * left.value + h10 * span * left.slope +
                        h01 * right.value + h11 * span * right.slope;
                }
            }
            return keys[keys.Length - 1].value;
        }

        private static float LastValueAtFrame(LovePlusBclanKeyframe[] keys, float frame)
        {
            var value = keys[0].value;
            foreach (var key in keys)
            {
                if (key.frame > frame)
                {
                    break;
                }
                value = key.value;
            }
            return value;
        }
    }

    public sealed class LovePlusUiAnimationClock
    {
        private readonly int frameCount;
        private readonly bool sourceLoop;

        public LovePlusUiAnimationClock(int frameCount, bool sourceLoop)
        {
            if (frameCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frameCount));
            }
            this.frameCount = frameCount;
            this.sourceLoop = sourceLoop;
            Loop = sourceLoop;
        }

        public float Frame { get; private set; }
        public bool Playing { get; private set; }
        public bool Loop { get; set; }
        public bool SourceLoop => sourceLoop;
        public int FrameCount => frameCount;

        public void Play() => Playing = true;
        public void Pause() => Playing = false;

        public void Restart()
        {
            Frame = 0f;
            Playing = true;
        }

        public void Seek(float frame)
        {
            Frame = Math.Max(0f, Math.Min(frameCount - 1f, frame));
        }

        public void Step(int delta)
        {
            Pause();
            Seek(Frame + delta);
        }

        public void Advance(float seconds)
        {
            if (!Playing || seconds <= 0f)
            {
                return;
            }
            var next = Frame + seconds * 60f;
            if (next < frameCount)
            {
                Frame = next;
                return;
            }
            if (Loop)
            {
                Frame = next % frameCount;
            }
            else
            {
                Frame = frameCount - 1f;
                Playing = false;
            }
        }
    }
}
