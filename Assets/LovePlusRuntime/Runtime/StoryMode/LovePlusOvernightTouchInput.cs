using System;

namespace LovePlus.Scenario
{
    /// <summary>The 5ab470 contact timers in the original upright touch coordinates.</summary>
    public sealed class LovePlusOvernightTouchInput
    {
        public readonly struct Reaction
        {
            internal Reaction(int region, LovePlusLoverTravelOvernight.TouchGesture gesture)
            {
                Region = region;
                Gesture = gesture;
            }

            public int Region { get; }
            public LovePlusLoverTravelOvernight.TouchGesture Gesture { get; }
        }

        private const int Outside = -1;
        private int region = Outside, previousX, previousY;
        private float stillTime, motionTime, soundTime;

        public bool IsPanning { get; private set; }
        public bool IsOnRegion => region != Outside && !IsPanning;

        public void Begin(int part, int x, int y)
        {
            Reset();
            IsPanning = part == Outside;
            Remember(part, x, y);
        }

        public Reaction? Sample(int part, int x, int y, float seconds, out bool playScrubSound)
        {
            playScrubSound = false;
            if (IsPanning) return null;
            if (part == Outside || part != region)
            {
                stillTime = motionTime = soundTime = 0f;
                Remember(part, x, y);
                return null;
            }

            var dx = Math.Abs(x - previousX);
            var dy = Math.Abs(y - previousY);
            Remember(part, x, y);
            // The original only applies the vertical cutoff in the dx < 10 branch.
            if (dx < 10 && dy > 40)
            {
                Reset();
                IsPanning = true;
                return null;
            }

            if (dx <= 2 && dy <= 2)
            {
                stillTime += seconds;
                return stillTime >= 1f ? Finish(LovePlusLoverTravelOvernight.TouchGesture.Hold) : null;
            }

            stillTime = 0f;
            motionTime += seconds;
            soundTime += seconds;
            if (soundTime >= .3f)
            {
                soundTime = 0f;
                playScrubSound = true;
            }
            return motionTime >= 1f ? Finish(LovePlusLoverTravelOvernight.TouchGesture.Drag) : null;
        }

        public Reaction? Release() => IsOnRegion ? Finish(LovePlusLoverTravelOvernight.TouchGesture.Tap) : null;

        public void Reset()
        {
            region = Outside;
            IsPanning = false;
            stillTime = motionTime = soundTime = 0f;
        }

        private void Remember(int part, int x, int y)
        {
            region = part;
            previousX = x;
            previousY = y;
        }

        private Reaction Finish(LovePlusLoverTravelOvernight.TouchGesture gesture)
        {
            var result = new Reaction(region, gesture);
            Reset();
            return result;
        }
    }
}
