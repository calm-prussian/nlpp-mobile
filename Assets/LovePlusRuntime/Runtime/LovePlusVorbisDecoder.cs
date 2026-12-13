using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LovePlus.Content
{
    /// <summary>Bounded in-memory dialogue decode using pinned libvorbis on all supported targets.</summary>
    public static class LovePlusVorbisDecoder
    {
#if UNITY_IOS && !UNITY_EDITOR
        private const string Library = "__Internal";
#else
        private const string Library = "loveplus_vorbis";
#endif

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int lp_vorbis_decode(byte[] data, int length, out IntPtr pcm,
            out int frames, out int channels, out int sampleRate);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern void lp_vorbis_free(IntPtr pcm);

        public readonly struct DecodedPcm
        {
            public readonly float[] Samples;
            public readonly int Frames;
            public readonly int Channels;
            public readonly int SampleRate;

            public DecodedPcm(float[] samples, int frames, int channels, int sampleRate)
            {
                Samples = samples;
                Frames = frames;
                Channels = channels;
                SampleRate = sampleRate;
            }
        }

        public static AudioClip Decode(byte[] data, string name) =>
            CreateClip(name, DecodeToPcm(data, null, null, null));

        public static AudioClip Decode(byte[] data, string name, int expectedFrames,
            int expectedChannels, int expectedRate) =>
            CreateClip(name, DecodeToPcm(data, expectedFrames, expectedChannels, expectedRate));

        /// <summary>Thread-safe Vorbis decode to managed float[] PCM (safe for Task.Run).</summary>
        public static DecodedPcm DecodeToPcm(byte[] data, int? expectedFrames = null,
            int? expectedChannels = null, int? expectedRate = null)
        {
            if (data == null || data.Length == 0) throw new InvalidDataException("Empty Vorbis voice.");
            var result = lp_vorbis_decode(data, data.Length, out var pcm,
                out var frames, out var channels, out var rate);
            try
            {
                if (result != 0) throw new InvalidDataException("Vorbis decode failed: " + result);
                if (frames <= 0 || channels <= 0 || rate <= 0)
                    throw new InvalidDataException("Vorbis decoded an empty PCM stream.");
                if (expectedFrames.HasValue &&
                    (frames != expectedFrames.Value || channels != expectedChannels.Value || rate != expectedRate.Value))
                    throw new InvalidDataException("Vorbis PCM shape differs from the voice index.");
                var samples = new float[checked(frames * channels)];
                Marshal.Copy(pcm, samples, 0, samples.Length);
                return new DecodedPcm(samples, frames, channels, rate);
            }
            finally
            {
                if (pcm != IntPtr.Zero) lp_vorbis_free(pcm);
            }
        }

        public static AudioClip CreateClip(string name, DecodedPcm pcm)
        {
            var clip = AudioClip.Create(name, pcm.Frames, pcm.Channels, pcm.SampleRate, false);
            if (!clip.SetData(pcm.Samples, 0))
            {
                UnityEngine.Object.Destroy(clip);
                throw new InvalidOperationException("Unity rejected decoded Vorbis samples.");
            }
            return clip;
        }
    }
}
