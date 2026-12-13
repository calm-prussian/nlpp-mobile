using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    //189d04 enqueues without replacing a full four-entry queue.1866d8 takes at
    //most one voice after the original timestamp-spacing and busy observations.
    public sealed class LovePlusPhotographyVoiceQueue
    {
        private readonly int[] voices = { -1, -1, -1, -1, -1 };
        private readonly float[] times = new float[5];
        public int LastPlayed => voices[0];
        public int[] CaptureVoices() => (int[])voices.Clone();
        public float[] CaptureTimes() => (float[])times.Clone();

        public LovePlusPhotographyVoiceQueue() { }
        public LovePlusPhotographyVoiceQueue(int[] observedVoices, float[] observedTimes)
        {
            if (observedVoices == null || observedVoices.Length != 5 || observedTimes == null || observedTimes.Length != 5)
                throw new ArgumentException("Original Task88 voice owner contains one prior and four pending entries.");
            Array.Copy(observedVoices, voices, 5);
            Array.Copy(observedTimes, times, 5);
        }
        public bool Enqueue(int voice, float elapsed)
        {
            if (voice < 0) throw new ArgumentOutOfRangeException(nameof(voice));
            for (var i = 1; i < 5; i++)
                if (voices[i] == -1)
                {
                    voices[i] = voice;
                    times[i] = elapsed;
                    return true;
                }
            return false;
        }
        public int? TakeReady(float elapsed, bool audioBusy)
        {
            if (audioBusy || voices[1] == -1 ||
                !(F(1f - F(times[1] - times[0])) <= F(elapsed - times[1])))
                return null;
            var result = voices[1];
            for (var i = 0; i < 4; i++)
            {
                voices[i] = voices[i + 1];
                times[i] = times[i + 1];
            }
            voices[4] = -1;
            times[4] = 0;
            return result;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
