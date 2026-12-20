using System;

namespace LovePlus.AI
{
    // An amplitude approximation for synthesized speech only. Original voice/phoneme tracks never use this.
    public sealed class LovePlusAiLipSyncTrack
    {
        private readonly int[] mouths;
        private readonly int framesPerWindow;
        public int FrameCount { get; }

        public LovePlusAiLipSyncTrack(LovePlusAiSpeechAudio audio)
        {
            FrameCount = audio.Samples.Length / audio.Channels;
            framesPerWindow = audio.SampleRate / 50;
            var levels = new double[(FrameCount + framesPerWindow - 1) / framesPerWindow];
            for (var i = 0; i < levels.Length; i++)
            {
                var first = i * framesPerWindow * audio.Channels;
                var end = Math.Min(first + framesPerWindow * audio.Channels, audio.Samples.Length);
                double energy = 0;
                for (var sample = first; sample < end; sample++)
                    energy += (double)audio.Samples[sample] * audio.Samples[sample];
                levels[i] = Math.Sqrt(energy / (end - first));
            }

            // Normalize each utterance, so loud cloned voices do not pin the mouth open.
            // A robust upper percentile avoids one transient setting the whole sentence's gain.
            var sorted = (double[])levels.Clone(); Array.Sort(sorted);
            var reference = sorted[(int)((sorted.Length - 1) * .9)];
            var openThreshold = Math.Max(.001, reference * .5);
            var closeThreshold = Math.Max(.0006, reference * .4);
            mouths = new int[levels.Length];
            var open = false; var changed = -5; var quietWindows = 0;
            for (var i = 0; i < levels.Length; i++)
            {
                quietWindows = levels[i] < closeThreshold ? quietWindows + 1 : 0;
                // Hysteresis, 40ms quiet confirmation and 100ms minimum poses prevent chatter
                // and give the existing face transition time to reach its destination.
                if (i - changed >= 5 && ((!open && levels[i] >= openThreshold) || (open && quietWindows >= 2)))
                { open = !open; changed = i; }
                mouths[i] = open ? 3 : 0;
            }
        }

        // AudioSource.timeSamples counts sample frames, independent of channels and render frame rate.
        public int MouthAt(int sampleFrame) => sampleFrame < 0 || sampleFrame >= FrameCount
            ? 0 : mouths[sampleFrame / framesPerWindow];
    }
}
