using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Hash-validates one original SF2 and exposes its signed 16-bit smpl PCM
    /// as cached Unity clips. Zone selection remains in the generated contract.
    /// </summary>
    public sealed class LovePlusSoundFontPcm : IDisposable
    {
        private sealed class VerifiedSignature
        {
            public long ByteLength;
            public int SampleDataOffset;
            public int SampleDataBytes;
            public string FullSha256;
            public string SamplePcmSha256;
        }

        private static readonly ConditionalWeakTable<byte[], VerifiedSignature> VerifiedBuffers =
            new ConditionalWeakTable<byte[], VerifiedSignature>();
        private static readonly object VerifyGate = new object();

        private readonly LovePlusRandomSoundFontData soundfont;
        private readonly byte[] data;
        private readonly Dictionary<string, AudioClip> clips =
            new Dictionary<string, AudioClip>(StringComparer.Ordinal);

        public static int LastHashComputationCountForTests { get; private set; }

        public LovePlusSoundFontPcm(LovePlusRandomSoundFontData font, byte[] source)
        {
            soundfont = font ?? throw new ArgumentNullException(nameof(font));
            data = source ?? throw new ArgumentNullException(nameof(source));
            if (data.LongLength != soundfont.bytes ||
                soundfont.sample_data_offset < 0 || soundfont.sample_data_bytes <= 0 ||
                (long)soundfont.sample_data_offset + soundfont.sample_data_bytes > data.LongLength ||
                !VerifyOrMatchCachedHashes(data, soundfont))
            {
                throw new FormatException("SoundFont bytes or smpl PCM hash differs.");
            }
        }

        private static bool VerifyOrMatchCachedHashes(byte[] source, LovePlusRandomSoundFontData font)
        {
            lock (VerifyGate)
            {
                if (VerifiedBuffers.TryGetValue(source, out var cached) &&
                    cached.ByteLength == source.LongLength &&
                    cached.SampleDataOffset == font.sample_data_offset &&
                    cached.SampleDataBytes == font.sample_data_bytes)
                {
                    return cached.FullSha256 == font.sha256 &&
                           cached.SamplePcmSha256 == font.sample_pcm_sha256;
                }
            }

            var fullHash = Sha256(source, 0, source.Length);
            var pcmHash = Sha256(source, font.sample_data_offset, font.sample_data_bytes);
            LastHashComputationCountForTests += 2;
            if (fullHash != font.sha256 || pcmHash != font.sample_pcm_sha256)
                return false;

            lock (VerifyGate)
            {
                VerifiedBuffers.Remove(source);
                VerifiedBuffers.Add(source, new VerifiedSignature
                {
                    ByteLength = source.LongLength,
                    SampleDataOffset = font.sample_data_offset,
                    SampleDataBytes = font.sample_data_bytes,
                    FullSha256 = fullHash,
                    SamplePcmSha256 = pcmHash,
                });
            }
            return true;
        }

        public AudioClip GetFullClip(LovePlusRandomResolvedSampleData sample) =>
            GetClip(sample, sample.start_frame, sample.end_frame, "full");

        public AudioClip GetIntroClip(LovePlusRandomResolvedSampleData sample) =>
            sample.loop_start_frame <= sample.start_frame
                ? null
                : GetClip(sample, sample.start_frame, sample.loop_start_frame, "intro");

        public AudioClip GetLoopClip(LovePlusRandomResolvedSampleData sample) =>
            GetClip(sample, sample.loop_start_frame, sample.loop_end_frame, "loop");

        private AudioClip GetClip(
            LovePlusRandomResolvedSampleData sample,
            int startFrame,
            int endFrame,
            string role)
        {
            if (sample == null || startFrame < 0 || endFrame <= startFrame ||
                endFrame > soundfont.sample_frame_count || sample.sample_rate <= 0)
            {
                throw new FormatException("Resolved SoundFont sample clip range is invalid.");
            }
            var key = $"{startFrame}:{endFrame}:{sample.sample_rate}:{sample.playback_ratio:R}";
            if (clips.TryGetValue(key, out var existing))
            {
                return existing;
            }
            var sourceFrames = endFrame - startFrame;
            var frames = Math.Max(1, (int)Math.Round(sourceFrames / sample.playback_ratio));
            var values = new float[frames];
            var byteOffset = soundfont.sample_data_offset + startFrame * 2;
            for (var index = 0; index < frames; index++)
            {
                var sourcePosition = Math.Min(sourceFrames - 1, index * sample.playback_ratio);
                var firstFrame = (int)sourcePosition;
                var secondFrame = Math.Min(sourceFrames - 1, firstFrame + 1);
                var fraction = (float)(sourcePosition - firstFrame);
                var first = ReadPcm(byteOffset + firstFrame * 2);
                var second = ReadPcm(byteOffset + secondFrame * 2);
                values[index] = Mathf.Lerp(first, second, fraction);
            }
            var clip = AudioClip.Create(
                $"{sample.sample_name}_{sample.sample_index}_{role}",
                frames,
                1,
                sample.sample_rate,
                false);
            if (clip == null || !clip.SetData(values, 0))
            {
                if (clip != null)
                {
                    DestroyClip(clip);
                }
                throw new InvalidOperationException("Unity could not create SoundFont PCM clip.");
            }
            clips.Add(key, clip);
            return clip;
        }

        private float ReadPcm(int offset)
        {
            var pcm = unchecked((short)(data[offset] | (data[offset + 1] << 8)));
            return pcm / 32768f;
        }

        public void Dispose()
        {
            foreach (var clip in clips.Values)
            {
                if (clip != null)
                {
                    DestroyClip(clip);
                }
            }
            clips.Clear();
        }

        private static void DestroyClip(AudioClip clip)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(clip);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private static string Sha256(byte[] value, int offset, int length)
        {
            using (var digest = SHA256.Create())
            {
                var hash = digest.ComputeHash(value, offset, length);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
