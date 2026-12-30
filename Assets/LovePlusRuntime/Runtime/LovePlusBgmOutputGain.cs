using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>Presentation mix adjustment; native archive/script gains stay unchanged.</summary>
    public sealed class LovePlusBgmOutputGain : MonoBehaviour
    {
        public const float Gain = 1.2589254f; // +2 dB, applied to music only.
        private static readonly HashSet<int> PrebakedClipIds = new HashSet<int>();

        public static void MarkClipPrebaked(AudioClip clip)
        {
            if (clip != null)
                PrebakedClipIds.Add(clip.GetInstanceID());
        }

        public static bool IsClipPrebaked(AudioClip clip) =>
            clip != null && PrebakedClipIds.Contains(clip.GetInstanceID());

        public static AudioSource CreateSource(Transform parent)
        {
            var host = new GameObject("Background Music Output");
            host.transform.SetParent(parent, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            host.AddComponent<LovePlusBgmOutputGain>();
            return source;
        }

        /// <summary>
        /// Creates a dedicated child BGM AudioSource whose PCM samples were already
        /// pre-processed with <see cref="ProcessSamplesInPlace"/> on a background worker,
        /// avoiding any managed <c>OnAudioFilterRead</c> callback on mobile DSP threads.
        /// </summary>
        public static AudioSource CreatePrebakedSource(Transform parent)
        {
            var host = new GameObject("Background Music Output");
            host.transform.SetParent(parent, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            host.AddComponent<LovePlusPrebakedBgmSource>();
            return source;
        }

        public static void ProcessSamplesInPlace(float[] samples)
        {
            if (samples == null) return;
            for (var index = 0; index < samples.Length; index++)
                samples[index] = ProcessSample(samples[index]);
        }

        public static void ProcessNativeSamplesInPlace(System.IntPtr pcm, int sampleCount)
        {
            if (pcm == System.IntPtr.Zero || sampleCount <= 0) return;
            const int chunkSize = 16384;
            var scratch = System.Buffers.ArrayPool<float>.Shared.Rent(chunkSize);
            try
            {
                var offset = 0;
                while (offset < sampleCount)
                {
                    var count = System.Math.Min(chunkSize, sampleCount - offset);
                    var ptr = System.IntPtr.Add(pcm, offset * sizeof(float));
                    System.Runtime.InteropServices.Marshal.Copy(ptr, scratch, 0, count);
                    for (var i = 0; i < count; i++)
                        scratch[i] = ProcessSample(scratch[i]);
                    System.Runtime.InteropServices.Marshal.Copy(scratch, 0, ptr, count);
                    offset += count;
                }
            }
            finally
            {
                System.Buffers.ArrayPool<float>.Shared.Return(scratch);
            }
        }

        /// <summary>
        /// Pre-applies +2 dB soft-knee BGM gain directly onto an uncompressed AudioClip once,
        /// allowing mobile Title/FileSelect BGM to run with zero managed OnAudioFilterRead callbacks.
        /// </summary>
        public static bool TryPrebakeClipInPlace(AudioClip clip)
        {
            if (clip == null || clip.samples <= 0 || clip.channels <= 0)
                return false;
            var instanceId = clip.GetInstanceID();
            if (PrebakedClipIds.Contains(instanceId))
                return true;
            if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
                return false;
            if (clip.loadState != AudioDataLoadState.Loaded)
                return false;

            var totalSamples = checked(clip.samples * clip.channels);
            var samples = new float[totalSamples];
            if (!clip.GetData(samples, 0))
                return false;
            ProcessSamplesInPlace(samples);
            if (!clip.SetData(samples, 0))
                return false;
            PrebakedClipIds.Add(instanceId);
            return true;
        }

        public static float ProcessSample(float sample)
        {
            var value = sample * Gain;
            var magnitude = value < 0 ? -value : value;
            // Soft knee leaves quiet samples linear and bounds isolated peaks.
            if (magnitude <= .9f) return value;
            var excess = magnitude - .9f;
            var limited = .9f + .1f * excess / (.1f + excess);
            return value < 0 ? -limited : limited;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            // Audio thread: no allocations or Unity object access.
            for (var index = 0; index < data.Length; index++)
                data[index] = ProcessSample(data[index]);
        }
    }

    /// <summary>Marker for dedicated child BGM AudioSources whose +2 dB gain was pre-baked during PCM decode.</summary>
    public sealed class LovePlusPrebakedBgmSource : MonoBehaviour
    {
    }

    /// <summary>
    /// Soft-knee output gain for Title BG Girl greeting voice so quiet voice clips
    /// (-7..-9 dBFS dry mono peaks) remain clear over mobile speakers without clipping.
    /// </summary>
    public sealed class LovePlusTitleVoiceOutputGain : MonoBehaviour
    {
        public const float TitleVoiceGain = 2.2387211f; // +7.0 dB
        private volatile bool boostActive;

        public bool BoostActive
        {
            get => boostActive;
            set
            {
                boostActive = value;
                if (this != null)
                    enabled = value;
            }
        }

        private void Awake() => enabled = boostActive;

        public static float ProcessSample(float sample, float gain)
        {
            var value = sample * gain;
            var magnitude = value < 0 ? -value : value;
            if (magnitude <= .85f) return value;
            var excess = magnitude - .85f;
            var limited = .85f + .14f * excess / (.14f + excess);
            return value < 0 ? -limited : limited;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (!boostActive) return;
            for (var index = 0; index < data.Length; index++)
                data[index] = ProcessSample(data[index], TitleVoiceGain);
        }
    }

    /// <summary>
    /// Per-channel DSP filter attached to each dedicated child voice AudioSource GameObject
    /// spawned by UnityScenarioVoicePlayback, ensuring Unity invokes OnAudioFilterRead
    /// on the active voice source rather than only on the idle template AudioSource.
    /// </summary>
    public sealed class LovePlusTitleVoiceChannelGain : MonoBehaviour
    {
        private volatile LovePlusTitleVoiceOutputGain owner;

        public void Bind(LovePlusTitleVoiceOutputGain controller) => owner = controller;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var controller = owner;
            if (controller == null || !controller.BoostActive) return;
            for (var index = 0; index < data.Length; index++)
                data[index] = LovePlusTitleVoiceOutputGain.ProcessSample(
                    data[index], LovePlusTitleVoiceOutputGain.TitleVoiceGain);
        }
    }
}
