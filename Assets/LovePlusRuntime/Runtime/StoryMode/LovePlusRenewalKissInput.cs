using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// RenewalSkinshipProcess input layer (56fda0 mode9, 56b3c0 state1).
    /// Region IDs must come from the animated character hit volumes, not UI
    /// rectangles. This class classifies input; it does not complete the scene,
    /// award relationship values or replace the native result/voice stages.
    /// </summary>
    public sealed class LovePlusRenewalKissInput
    {
        // Original float literals at 570328/57032c. Timers 4 and 5 are
        // restarted together while idle or when the pointer misses the model.
        public const float ShortHoldSeconds = 0.5f;
        public const float LongHoldSeconds = 2f;

        private int gesture;
        private byte region;
        private double elapsed;
        private bool wasHeld;

        public int Gesture => gesture;
        public byte Region => region;
        public double HoldElapsedSeconds => elapsed;
        public bool Pressed { get; private set; }

        public void Reset()
        {
            gesture = 0;
            region = 0;
            elapsed = 0;
            wasHeld = Pressed = false;
        }

        /// <param name="held">Native input+7c, including the first pressed frame.</param>
        /// <param name="released">Native input+7e (one release frame).</param>
        /// <param name="hitRegion">Result of 231168/1fc7c8, 0 for a miss.</param>
        /// <param name="elapsedSeconds">Unpaused monotonic time since the last input sample.</param>
        public void Step(bool held, bool released, byte hitRegion, double elapsedSeconds)
        {
            if (hitRegion > 24) throw new ArgumentOutOfRangeException(nameof(hitRegion));
            if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
            if (held && released) throw new ArgumentException("A pointer cannot be held and released in one native sample.");
            Pressed = held && !wasHeld;
            wasHeld = held;
            elapsed += elapsedSeconds;

            if (!held && !released)
            {
                Reset();
                return;
            }
            if (!held)
            {
                gesture = gesture == 1 ? 6 : 7;
            }
            else if (elapsed >= LongHoldSeconds)
            {
                if (gesture == 3) gesture = 4;
                else if (gesture == 4) gesture = 5;
            }
            else if (elapsed >= ShortHoldSeconds)
            {
                if (gesture == 1) gesture = 2;
                else if (gesture == 2) gesture = 3;
            }
            else gesture = 1;

            var previousRegion = region;
            region = hitRegion;
            if (region == 0)
            {
                gesture = gesture == 7 ? 0 : 7;
                elapsed = 0;
            }
            else if (region == 3 || region == 4)
            {
                // Native treats the two regions as one continuous hold.
                if (previousRegion != 0 && previousRegion != 3 && previousRegion != 4)
                    gesture = gesture == 1 ? 6 : 7;
            }
            else if (previousRegion != region)
            {
                gesture = gesture == 1 ? 6 : 7;
            }
        }

        /// <summary>
        /// Return native +261 input kind (0..4), or -1 when this sample is not
        /// an attempt. It deliberately takes the current original cue (+23e).
        /// A valid input is not necessarily a successful kiss.
        /// </summary>
        public int ClassifyAttempt(int cue)
            => ClassifyAttempt(cue, region, gesture);

        internal static int ClassifyAttempt(int cue, byte region, int gesture)
        {
            if (cue < 0 || cue > 4) throw new ArgumentOutOfRangeException(nameof(cue));
            if (gesture == 5 || region == 0) return -1;
            switch (region)
            {
                case 1:
                case 2: return gesture == 6 ? 0 : -1;
                case 3:
                case 4: return gesture == 4 ? 4 : gesture == 6 ? 3 : -1;
                case 5:
                case 6: return gesture == 6 && (cue == 1 || cue == 2) ? cue : -1;
                case 9: return gesture == 6 && cue <= 2 ? cue : -1;
                case 10:
                case 12: return gesture == 6 ? 1 : -1;
                case 11:
                case 13: return gesture == 6 ? 2 : -1;
                default: return -1;
            }
        }

        public LovePlusRenewalKissInputSnapshot Capture() => new LovePlusRenewalKissInputSnapshot
        {
            Gesture = gesture, Region = region, HoldElapsedSeconds = elapsed
        };

        public void Restore(LovePlusRenewalKissInputSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.Gesture < 0 || snapshot.Gesture > 7 || snapshot.Region > 24 ||
                double.IsNaN(snapshot.HoldElapsedSeconds) || double.IsInfinity(snapshot.HoldElapsedSeconds) ||
                snapshot.HoldElapsedSeconds < 0)
                throw new FormatException("Invalid renewal kiss input snapshot.");
            gesture = snapshot.Gesture;
            region = snapshot.Region;
            elapsed = snapshot.HoldElapsedSeconds;
            wasHeld = gesture is >= 1 and <= 5;
            Pressed = false;
        }
    }

    [Serializable]
    public sealed class LovePlusRenewalKissInputSnapshot
    {
        public int Gesture;
        public byte Region;
        public double HoldElapsedSeconds;
    }
}
