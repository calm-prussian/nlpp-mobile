using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Task88 +68, original 1864ac. Inputs are the recognizer result and
    /// the ten signed amplitude samples consumed by 6be8f4, not a synthetic word event.</summary>
    public sealed class LovePlusPhotographyInput
    {
        public byte RecognizedEvent { get; private set; }
        public float SustainedAmplitudeSeconds { get; private set; }
        public bool RecognitionActive { get; private set; }
        public bool SustainedAmplitude { get; private set; }
        public bool EventFifteenWithAmplitude { get; private set; }

        public LovePlusPhotographyInput(float sustainedAmplitudeSeconds = 0)
        {
            if (float.IsNaN(sustainedAmplitudeSeconds) || float.IsInfinity(sustainedAmplitudeSeconds) || sustainedAmplitudeSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(sustainedAmplitudeSeconds));
            SustainedAmplitudeSeconds = sustainedAmplitudeSeconds;
        }

        // 18661c / 1865e0. Device start/stop must complete in the actual host first.
        public void ObserveRecognitionActive(bool active) => RecognitionActive = active;

        /// <returns>True when the actual recognizer must stop, install the original
        /// descriptor 8a72e8 (44 entries), and restart, in that order.</returns>
        public bool Update(bool recognizerPresent, bool hasRecognitionResult, int recognitionId, int[] amplitudeSamples, float seconds)
        {
            if (amplitudeSamples == null || amplitudeSamples.Length != 10)
                throw new ArgumentException("Original microphone window contains ten samples.", nameof(amplitudeSamples));
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            var restart = recognizerPresent && RecognitionActive && hasRecognitionResult;
            RecognizedEvent = restart ? unchecked((byte)(recognitionId + 1)) : (byte)0;
            var amplitude = ReadAmplitude(amplitudeSamples);
            SustainedAmplitude = false;
            EventFifteenWithAmplitude = false;
            if (amplitude < 20 || RecognizedEvent != 0)
                SustainedAmplitudeSeconds = 0;
            else
            {
                SustainedAmplitudeSeconds = F(SustainedAmplitudeSeconds + seconds);
                SustainedAmplitude = SustainedAmplitudeSeconds >= 1.5f;
            }
            EventFifteenWithAmplitude = amplitude > 0 && RecognizedEvent == 15;
            return restart;
        }

        public const int SyntheticSpeechAmplitude = 12;

        public static int ReadAmplitude(int[] samples)
        {
            if (samples == null || samples.Length != 10) throw new ArgumentException(nameof(samples));
            int sum = 0;
            for (var i = 0; i < 10; i++) sum = unchecked(sum + samples[i]);
            // Original signed sum -> float32 -> multiply .1 -> signed truncation -> abs.
            return Math.Abs((int)F(F(sum) * .1f));
        }

        /// <summary>
        /// Supplies the recognized speech segment's non-zero amplitude when Whisper ASR completes
        /// after trailing silence (or when the accessible text panel submits a command) so word #15
        /// ('ワ' / '哇', zero-based ID 14) satisfies original 1864ac amplitude &gt; 0 gating (330 -&gt; 331).
        /// </summary>
        public static int[] ResolveRecognitionAmplitudeWindow(
            int[] liveAmplitudeSamples,
            bool hasRecognitionResult,
            int speechSegmentAmplitude)
        {
            if (liveAmplitudeSamples == null || liveAmplitudeSamples.Length != 10)
                liveAmplitudeSamples = new int[10];
            if (!hasRecognitionResult || speechSegmentAmplitude <= 0 || ReadAmplitude(liveAmplitudeSamples) > 0)
                return liveAmplitudeSamples;
            var clamped = Math.Min(341, speechSegmentAmplitude);
            var window = new int[10];
            for (var i = 0; i < 10; i++)
                window[i] = clamped;
            return window;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
