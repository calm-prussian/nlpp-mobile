using System;

namespace LovePlus.Scenario
{
    /// <summary>Original 5d0090 and 5cf30c state, independent for each of the
    /// two face screens. All random draws consume the scenario's native stream.</summary>
    public sealed class LovePlusTravelDreamFaceState
    {
        public sealed class Eye
        {
            public int Countdown;
            public bool DoubleBlink;
            public int PendingFirst = -1, PendingSecond = -1, PendingLast = -1;
        }
        public sealed class Mouth
        {
            public bool Enabled; // Original5c137c layer+2a initializes0; native5c74a4 enables it.
            public int MissingPhonemeTicks, FallbackCursor;
        }
        private readonly Func<uint, uint> random;
        public Eye[] Eyes { get; } = new Eye[8];
        public bool UsePhonemes { get; set; } = true;
        public LovePlusTravelDreamFaceState(Func<uint, uint> nativeRandom)
        {
            random = nativeRandom ?? throw new ArgumentNullException(nameof(nativeRandom));
            for (var index = 0; index < Eyes.Length; index++)
                Eyes[index] = new Eye { Countdown = unchecked((int)random(120)) + 10 };
        }
        public static void QueueEye(Eye eye, int currentAct, int expression)
        {
            var current = currentAct / 3 * 3;
            var next = unchecked(expression * 3);
            eye.PendingFirst = Math.Max(-1, unchecked(current + 1));
            eye.PendingSecond = Math.Max(-1, unchecked(next + 2));
            eye.PendingLast = Math.Max(-1, next);
        }
        public void TickEye(int slot, bool finished, Action<int> play, Action<int> enqueue, Action restart)
        {
            if (!finished) return;
            var eye = Eyes[slot];
            if (eye.PendingFirst != -1)
            {
                play(eye.PendingFirst); enqueue(eye.PendingSecond); enqueue(eye.PendingLast);
                eye.PendingFirst = eye.PendingSecond = eye.PendingLast = -1;
                eye.DoubleBlink = false;
                eye.Countdown = unchecked((int)random(120)) + 10;
                return;
            }
            eye.Countdown--;
            if (eye.Countdown >= 0) return;
            restart();
            if (!eye.DoubleBlink && random(100) < 30)
            { eye.Countdown = 0; eye.DoubleBlink = true; }
            else
            { eye.DoubleBlink = false; eye.Countdown = unchecked((int)random(120)) + 10; }
        }
        private static readonly int[] QuietFallback = { 4, 5, 2, 3, 4, 5, 2 };
        private static readonly int[] LoudFallback = { 1, 5, 2, 3, 4, 5, 1 };
        // Audio level is the original voice channel's 6db3ac output. It must
        // not be replaced by the user's volume slider or an invented voice.
        public void TickMouth(Mouth mouth, int currentAct, bool activeAnimation, bool voicePlaying,
            int audioKind, float audioLevel, int phoneme, Action<int> play, Action<float> freezeFrame)
        {
            if (!activeAnimation) return;
            if (!mouth.Enabled || !voicePlaying)
            { if ((currentAct & 1) == 0) play(unchecked(currentAct + 1)); return; }
            if (!UsePhonemes)
            { if ((currentAct & int.MinValue) == 0 && (currentAct & 1) != 0) play(currentAct - 1); return; }
            // Native ARM compares the signed float bits after VMOV, including
            // zero-volume NaNs; preserve that gate rather than C# float ordering.
            var levelBits = BitConverter.ToInt32(BitConverter.GetBytes(audioLevel), 0);
            if (audioKind != 4 || levelBits < 0x3d8f5c2a) phoneme = 0;
            else if (phoneme == 0 || phoneme == -1)
            {
                mouth.MissingPhonemeTicks++;
                if (mouth.MissingPhonemeTicks > 59)
                {
                    var sequence = levelBits > 0x3d8f5c28 ? LoudFallback : QuietFallback;
                    phoneme = sequence[mouth.FallbackCursor / 2 % 7];
                    if (++mouth.FallbackCursor > 999) mouth.FallbackCursor = 0;
                }
            }
            else { mouth.MissingPhonemeTicks = 0; mouth.FallbackCursor = 0; }
            if (phoneme >= 1 && phoneme <= 5)
            {
                if ((currentAct & int.MinValue) == 0 && (currentAct & 1) != 0) play(currentAct - 1);
                // Actual ARM vmul by s17=5; decompiler omitted this multiply.
                freezeFrame((phoneme - 1) * 5f);
            }
            else if ((phoneme == 0 || phoneme == -1) && (currentAct & 1) == 0) play(unchecked(currentAct + 1));
        }
    }
}
