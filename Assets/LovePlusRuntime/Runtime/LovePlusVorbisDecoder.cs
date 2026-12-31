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

        public sealed class NativeDecodedPcm : IDisposable
        {
            private IntPtr pcm;
            public readonly int Frames;
            public readonly int Channels;
            public readonly int SampleRate;

            public IntPtr Buffer => pcm;
            public int SampleCount => checked(Frames * Channels);

            internal NativeDecodedPcm(IntPtr pcm, int frames, int channels, int sampleRate)
            {
                this.pcm = pcm;
                Frames = frames;
                Channels = channels;
                SampleRate = sampleRate;
            }

            ~NativeDecodedPcm() => Dispose();

            public void Dispose()
            {
                var ptr = System.Threading.Interlocked.Exchange(ref pcm, IntPtr.Zero);
                if (ptr != IntPtr.Zero)
                    lp_vorbis_free(ptr);
                GC.SuppressFinalize(this);
            }
        }

        public static AudioClip Decode(byte[] data, string name)
        {
            using var pcm = DecodeToNativePcm(data, null, null, null);
            return CreateClip(name, pcm);
        }

        public static AudioClip Decode(byte[] data, string name, int expectedFrames,
            int expectedChannels, int expectedRate)
        {
            using var pcm = DecodeToNativePcm(data, expectedFrames, expectedChannels, expectedRate);
            return CreateClip(name, pcm);
        }

        /// <summary>
        /// Thread-safe Vorbis decode keeping PCM in native malloc memory so large BGM tracks
        /// (40-70 MB float PCM) never allocate on the IL2CPP Boehm GC managed heap.
        /// </summary>
        public static NativeDecodedPcm DecodeToNativePcm(byte[] data, int? expectedFrames = null,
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
                var owner = new NativeDecodedPcm(pcm, frames, channels, rate);
                pcm = IntPtr.Zero;
                return owner;
            }
            finally
            {
                if (pcm != IntPtr.Zero) lp_vorbis_free(pcm);
            }
        }

        /// <summary>Thread-safe Vorbis decode to managed float[] PCM (safe for Task.Run).</summary>
        public static DecodedPcm DecodeToPcm(byte[] data, int? expectedFrames = null,
            int? expectedChannels = null, int? expectedRate = null)
        {
            using var native = DecodeToNativePcm(data, expectedFrames, expectedChannels, expectedRate);
            var samples = new float[native.SampleCount];
            Marshal.Copy(native.Buffer, samples, 0, samples.Length);
            return new DecodedPcm(samples, native.Frames, native.Channels, native.SampleRate);
        }

        public static AudioClip CreateClip(string name, NativeDecodedPcm pcm)
        {
            if (pcm == null || pcm.Buffer == IntPtr.Zero)
                throw new ArgumentNullException(nameof(pcm));
            var clip = AudioClip.Create(name, pcm.Frames, pcm.Channels, pcm.SampleRate, false);
            const int chunkFrames = 65536;
            var channels = pcm.Channels;
            var maxChunkSamples = chunkFrames * channels;
            float[] exactTail = null;
            var rented = System.Buffers.ArrayPool<float>.Shared.Rent(maxChunkSamples);
            try
            {
                // Note: AudioClip.SetData reads data.Length samples starting at offsetSamples frames.
                // Use an exact-sized reusable buffer for full chunks and exact tail for the final partial chunk.
                var fullChunk = rented.Length == maxChunkSamples ? rented : new float[maxChunkSamples];
                var frameOffset = 0;
                while (frameOffset < pcm.Frames)
                {
                    var framesThisChunk = Math.Min(chunkFrames, pcm.Frames - frameOffset);
                    var samplesThisChunk = framesThisChunk * channels;
                    float[] targetBuffer;
                    if (samplesThisChunk == maxChunkSamples)
                    {
                        targetBuffer = fullChunk;
                    }
                    else
                    {
                        exactTail = new float[samplesThisChunk];
                        targetBuffer = exactTail;
                    }
                    var srcPtr = IntPtr.Add(pcm.Buffer, frameOffset * channels * sizeof(float));
                    Marshal.Copy(srcPtr, targetBuffer, 0, samplesThisChunk);
                    if (!clip.SetData(targetBuffer, frameOffset))
                    {
                        UnityEngine.Object.Destroy(clip);
                        throw new InvalidOperationException("Unity rejected decoded Vorbis samples.");
                    }
                    frameOffset += framesThisChunk;
                }
                return clip;
            }
            finally
            {
                System.Buffers.ArrayPool<float>.Shared.Return(rented);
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

        /// <summary>
        /// Uploads a large <see cref="NativeDecodedPcm"/> buffer into a new <see cref="AudioClip"/>
        /// across multiple frames within <paramref name="maxSliceMs"/> so multi-minute BGM loops
        /// never stall high-refresh UI animations on the Unity main thread.
        /// </summary>
        public static System.Collections.IEnumerator CreateClipChunkedCoroutine(
            string name,
            NativeDecodedPcm pcm,
            long maxSliceMs,
            Action<AudioClip> onCompleted)
        {
            if (pcm == null || pcm.Buffer == IntPtr.Zero)
                throw new ArgumentNullException(nameof(pcm));
            var clip = AudioClip.Create(name, pcm.Frames, pcm.Channels, pcm.SampleRate, false);
            const int chunkFrames = 65536;
            var channels = pcm.Channels;
            var maxChunkSamples = chunkFrames * channels;
            float[] exactTail = null;
            var rented = System.Buffers.ArrayPool<float>.Shared.Rent(maxChunkSamples);
            var sliceWatch = System.Diagnostics.Stopwatch.StartNew();
            var completed = false;
            try
            {
                var fullChunk = rented.Length == maxChunkSamples ? rented : new float[maxChunkSamples];
                var frameOffset = 0;
                while (frameOffset < pcm.Frames)
                {
                    if (pcm.Buffer == IntPtr.Zero)
                        yield break;
                    var framesThisChunk = Math.Min(chunkFrames, pcm.Frames - frameOffset);
                    var samplesThisChunk = framesThisChunk * channels;
                    float[] targetBuffer;
                    if (samplesThisChunk == maxChunkSamples)
                    {
                        targetBuffer = fullChunk;
                    }
                    else
                    {
                        exactTail = new float[samplesThisChunk];
                        targetBuffer = exactTail;
                    }
                    var srcPtr = IntPtr.Add(pcm.Buffer, frameOffset * channels * sizeof(float));
                    Marshal.Copy(srcPtr, targetBuffer, 0, samplesThisChunk);
                    if (!clip.SetData(targetBuffer, frameOffset))
                        throw new InvalidOperationException("Unity rejected decoded Vorbis samples.");
                    frameOffset += framesThisChunk;
                    if (frameOffset < pcm.Frames && maxSliceMs > 0 && sliceWatch.ElapsedMilliseconds >= maxSliceMs)
                    {
                        yield return null;
                        sliceWatch.Restart();
                    }
                }
                completed = true;
                onCompleted?.Invoke(clip);
            }
            finally
            {
                System.Buffers.ArrayPool<float>.Shared.Return(rented);
                if (!completed && clip != null)
                    UnityEngine.Object.Destroy(clip);
            }
        }
    }
}
