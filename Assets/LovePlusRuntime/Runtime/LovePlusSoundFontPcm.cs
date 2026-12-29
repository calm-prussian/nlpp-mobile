using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using UnityEngine;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusSf2Articulation
    {
        public const float MinimumAntiClickReleaseSeconds = 0.018f;

        public readonly float DelaySeconds;
        public readonly float AttackSeconds;
        public readonly float HoldSeconds;
        public readonly float DecaySeconds;
        public readonly float SustainLevel;
        public readonly float ReleaseSeconds;
        public readonly float VibratoDelaySeconds;
        public readonly float VibratoFrequencyHz;
        public readonly float VibratoDepthSemitones;

        public LovePlusSf2Articulation(
            float delaySeconds,
            float attackSeconds,
            float holdSeconds,
            float decaySeconds,
            float sustainLevel,
            float releaseSeconds,
            float vibratoDelaySeconds,
            float vibratoFrequencyHz,
            float vibratoDepthSemitones)
        {
            DelaySeconds = Mathf.Max(0f, delaySeconds);
            AttackSeconds = Mathf.Max(0f, attackSeconds);
            HoldSeconds = Mathf.Max(0f, holdSeconds);
            DecaySeconds = Mathf.Max(0f, decaySeconds);
            SustainLevel = Mathf.Clamp01(sustainLevel);
            ReleaseSeconds = Mathf.Clamp(Mathf.Max(MinimumAntiClickReleaseSeconds, releaseSeconds), MinimumAntiClickReleaseSeconds, 4f);
            VibratoDelaySeconds = Mathf.Max(0f, vibratoDelaySeconds);
            VibratoFrequencyHz = Mathf.Clamp(vibratoFrequencyHz <= 0f ? 6f : vibratoFrequencyHz, 0.1f, 30f);
            VibratoDepthSemitones = Mathf.Clamp(vibratoDepthSemitones, -12f, 12f);
        }

        public static LovePlusSf2Articulation Default =>
            new LovePlusSf2Articulation(0f, 0f, 0f, 0f, 1f, MinimumAntiClickReleaseSeconds, 0f, 6f, 0f);

        public float EvaluateAmplitude(double noteElapsedSeconds, double? noteOffElapsedSeconds)
        {
            var sustain = EvaluatePreRelease(noteElapsedSeconds);
            if (!noteOffElapsedSeconds.HasValue)
                return sustain;
            var rel = noteOffElapsedSeconds.Value;
            if (rel <= 0.0)
                return sustain;
            if (rel >= ReleaseSeconds)
                return 0f;
            var t = 1f - (float)(rel / ReleaseSeconds);
            return sustain * (t * t);
        }

        public float EvaluatePreRelease(double elapsed)
        {
            if (elapsed < DelaySeconds)
                return AttackSeconds > 0.004f ? 0f : 1f;
            var t = (float)(elapsed - DelaySeconds);
            if (AttackSeconds > 0.0005f)
            {
                if (t < AttackSeconds)
                    return Mathf.Clamp01(t / AttackSeconds);
                t -= AttackSeconds;
            }
            if (t < HoldSeconds)
                return 1f;
            t -= HoldSeconds;
            if (DecaySeconds > 0.0005f && SustainLevel < 0.999f)
            {
                if (t < DecaySeconds)
                {
                    var frac = Mathf.Clamp01(t / DecaySeconds);
                    return Mathf.Lerp(1f, SustainLevel, frac);
                }
            }
            return SustainLevel;
        }
    }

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
        private readonly Dictionary<(int Preset, int Bank, int Key, int Velocity, int Instrument, int Sample), LovePlusSf2Articulation> articulations =
            new Dictionary<(int, int, int, int, int, int), LovePlusSf2Articulation>();
        private Sf2PdtaIndex parsedPdta;
        private bool pdtaParsed;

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

        public LovePlusSf2Articulation GetArticulation(LovePlusRandomResolvedSampleData sample)
        {
            if (sample == null)
                return LovePlusSf2Articulation.Default;
            var cacheKey = (sample.preset, sample.bank, sample.key, sample.velocity, sample.instrument_index, sample.sample_index);
            if (articulations.TryGetValue(cacheKey, out var cached))
                return cached;
            if (!pdtaParsed)
            {
                pdtaParsed = true;
                parsedPdta = Sf2PdtaIndex.TryParse(data);
            }
            var resolved = parsedPdta != null
                ? parsedPdta.Resolve(sample)
                : LovePlusSf2Articulation.Default;
            articulations[cacheKey] = resolved;
            return resolved;
        }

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

        private sealed class Sf2PdtaIndex
        {
            public int PhdrOff, PhdrLen;
            public int PbagOff, PbagLen;
            public int PgenOff, PgenLen;
            public int InstOff, InstLen;
            public int IbagOff, IbagLen;
            public int IgenOff, IgenLen;
            public byte[] Buffer;

            public static Sf2PdtaIndex TryParse(byte[] buf)
            {
                if (buf == null || buf.Length < 44) return null;
                if (!MatchFourCc(buf, 0, 'R', 'I', 'F', 'F') ||
                    !MatchFourCc(buf, 8, 's', 'f', 'b', 'k'))
                    return null;
                var pos = 12;
                while (pos + 8 <= buf.Length)
                {
                    var chunkLen = ReadInt32(buf, pos + 4);
                    if (chunkLen < 0 || pos + 8 + chunkLen > buf.Length) break;
                    if (MatchFourCc(buf, pos, 'L', 'I', 'S', 'T') &&
                        chunkLen >= 4 &&
                        MatchFourCc(buf, pos + 8, 'p', 'd', 't', 'a'))
                    {
                        var idx = new Sf2PdtaIndex { Buffer = buf };
                        var sub = pos + 12;
                        var end = pos + 8 + chunkLen;
                        while (sub + 8 <= end)
                        {
                            var subLen = ReadInt32(buf, sub + 4);
                            if (subLen < 0 || sub + 8 + subLen > end) break;
                            var dataOff = sub + 8;
                            if (MatchFourCc(buf, sub, 'p', 'h', 'd', 'r')) { idx.PhdrOff = dataOff; idx.PhdrLen = subLen; }
                            else if (MatchFourCc(buf, sub, 'p', 'b', 'a', 'g')) { idx.PbagOff = dataOff; idx.PbagLen = subLen; }
                            else if (MatchFourCc(buf, sub, 'p', 'g', 'e', 'n')) { idx.PgenOff = dataOff; idx.PgenLen = subLen; }
                            else if (MatchFourCc(buf, sub, 'i', 'n', 's', 't')) { idx.InstOff = dataOff; idx.InstLen = subLen; }
                            else if (MatchFourCc(buf, sub, 'i', 'b', 'a', 'g')) { idx.IbagOff = dataOff; idx.IbagLen = subLen; }
                            else if (MatchFourCc(buf, sub, 'i', 'g', 'e', 'n')) { idx.IgenOff = dataOff; idx.IgenLen = subLen; }
                            sub = dataOff + subLen + (subLen & 1);
                        }
                        if (idx.InstLen >= 44 && idx.IbagLen >= 4 && idx.IgenLen >= 4)
                            return idx;
                    }
                    pos += 8 + chunkLen + (chunkLen & 1);
                }
                return null;
            }

            public LovePlusSf2Articulation Resolve(LovePlusRandomResolvedSampleData sample)
            {
                short delayTc = -12000, attackTc = -12000, holdTc = -12000, decayTc = -12000, releaseTc = -12000;
                short sustainCb = 0;
                short vibDelayTc = -12000, vibFreqCents = 0, vibPitchCents = 0;
                short modFreqCents = 0, modPitchCents = 0;

                // 1. Instrument global + matching sample zone.
                var instCount = InstLen / 22;
                var instIdx = sample.instrument_index;
                if (instIdx >= 0 && instIdx + 1 < instCount)
                {
                    int bagStart = ReadUInt16(Buffer, InstOff + instIdx * 22 + 20);
                    int bagEnd = ReadUInt16(Buffer, InstOff + (instIdx + 1) * 22 + 20);
                    var ibagCount = IbagLen / 4;
                    if (bagStart >= 0 && bagEnd <= ibagCount && bagStart < bagEnd)
                    {
                        for (var b = bagStart; b < bagEnd; b++)
                        {
                            int genStart = ReadUInt16(Buffer, IbagOff + b * 4);
                            int genEnd = b + 1 < ibagCount ? ReadUInt16(Buffer, IbagOff + (b + 1) * 4) : IgenLen / 4;
                            var isGlobal = !ZoneHasGenerator(IgenOff, IgenLen, genStart, genEnd, 53, out var zoneSample);
                            if (!isGlobal && zoneSample != sample.sample_index) continue;
                            if (!isGlobal && !ZoneMatchesKeyVel(IgenOff, IgenLen, genStart, genEnd, sample.key, sample.velocity))
                                continue;
                            ApplyGenerators(IgenOff, IgenLen, genStart, genEnd, additive: false,
                                ref delayTc, ref attackTc, ref holdTc, ref decayTc, ref sustainCb, ref releaseTc,
                                ref vibDelayTc, ref vibFreqCents, ref vibPitchCents, ref modFreqCents, ref modPitchCents);
                            if (!isGlobal) break;
                        }
                    }
                }

                // 2. Preset global + matching instrument zone (additive in SF2 2.01).
                var phdrCount = PhdrLen / 38;
                var pbagCount = PbagLen / 4;
                for (var p = 0; p + 1 < phdrCount; p++)
                {
                    var pOff = PhdrOff + p * 38;
                    int preset = ReadUInt16(Buffer, pOff + 20);
                    int bank = ReadUInt16(Buffer, pOff + 22);
                    if (preset != sample.preset || bank != sample.bank) continue;
                    int bagStart = ReadUInt16(Buffer, pOff + 24);
                    int bagEnd = ReadUInt16(Buffer, pOff + 38 + 24);
                    if (bagStart < 0 || bagEnd > pbagCount || bagStart >= bagEnd) break;
                    for (var b = bagStart; b < bagEnd; b++)
                    {
                        int genStart = ReadUInt16(Buffer, PbagOff + b * 4);
                        int genEnd = b + 1 < pbagCount ? ReadUInt16(Buffer, PbagOff + (b + 1) * 4) : PgenLen / 4;
                        var isGlobal = !ZoneHasGenerator(PgenOff, PgenLen, genStart, genEnd, 41, out var zoneInst);
                        if (!isGlobal && zoneInst != sample.instrument_index) continue;
                        if (!isGlobal && !ZoneMatchesKeyVel(PgenOff, PgenLen, genStart, genEnd, sample.key, sample.velocity))
                            continue;
                        ApplyGenerators(PgenOff, PgenLen, genStart, genEnd, additive: true,
                            ref delayTc, ref attackTc, ref holdTc, ref decayTc, ref sustainCb, ref releaseTc,
                            ref vibDelayTc, ref vibFreqCents, ref vibPitchCents, ref modFreqCents, ref modPitchCents);
                        if (!isGlobal) break;
                    }
                    break;
                }

                var lfoPitchCents = Math.Abs(vibPitchCents) >= Math.Abs(modPitchCents) ? vibPitchCents : modPitchCents;
                var lfoFreqCents = Math.Abs(vibPitchCents) >= Math.Abs(modPitchCents) ? vibFreqCents : modFreqCents;
                var lfoFreqHz = 8.176f * Mathf.Pow(2f, lfoFreqCents / 1200f);

                return new LovePlusSf2Articulation(
                    TimecentsToSeconds(delayTc),
                    TimecentsToSeconds(attackTc),
                    TimecentsToSeconds(holdTc),
                    TimecentsToSeconds(decayTc),
                    SustainCentibelsToLinear(sustainCb),
                    TimecentsToSeconds(releaseTc),
                    TimecentsToSeconds(vibDelayTc),
                    lfoFreqHz,
                    lfoPitchCents / 100f);
            }

            private bool ZoneHasGenerator(int genOff, int genLen, int start, int end, int targetOper, out int amountU16)
            {
                amountU16 = -1;
                var maxGen = genLen / 4;
                end = Math.Min(end, maxGen);
                for (var g = Math.Max(0, start); g < end; g++)
                {
                    var off = genOff + g * 4;
                    if (ReadUInt16(Buffer, off) == targetOper)
                    {
                        amountU16 = ReadUInt16(Buffer, off + 2);
                        return true;
                    }
                }
                return false;
            }

            private bool ZoneMatchesKeyVel(int genOff, int genLen, int start, int end, int key, int vel)
            {
                var maxGen = genLen / 4;
                end = Math.Min(end, maxGen);
                for (var g = Math.Max(0, start); g < end; g++)
                {
                    var off = genOff + g * 4;
                    int oper = ReadUInt16(Buffer, off);
                    if (oper == 43)
                    {
                        int lo = Buffer[off + 2], hi = Buffer[off + 3];
                        if (key < lo || key > hi) return false;
                    }
                    else if (oper == 44)
                    {
                        int lo = Buffer[off + 2], hi = Buffer[off + 3];
                        if (vel < lo || vel > hi) return false;
                    }
                }
                return true;
            }

            private void ApplyGenerators(
                int genOff, int genLen, int start, int end, bool additive,
                ref short delayTc, ref short attackTc, ref short holdTc, ref short decayTc,
                ref short sustainCb, ref short releaseTc,
                ref short vibDelayTc, ref short vibFreqCents, ref short vibPitchCents,
                ref short modFreqCents, ref short modPitchCents)
            {
                var maxGen = genLen / 4;
                end = Math.Min(end, maxGen);
                for (var g = Math.Max(0, start); g < end; g++)
                {
                    var off = genOff + g * 4;
                    int oper = ReadUInt16(Buffer, off);
                    short val = unchecked((short)ReadUInt16(Buffer, off + 2));
                    switch (oper)
                    {
                        case 22: modFreqCents = Combine(modFreqCents, val, additive); break;
                        case 23: vibDelayTc = Combine(vibDelayTc, val, additive); break;
                        case 24: vibFreqCents = Combine(vibFreqCents, val, additive); break;
                        case 25: modPitchCents = Combine(modPitchCents, val, additive); break;
                        case 26: vibPitchCents = Combine(vibPitchCents, val, additive); break;
                        case 33: delayTc = Combine(delayTc, val, additive); break;
                        case 34: attackTc = Combine(attackTc, val, additive); break;
                        case 35: holdTc = Combine(holdTc, val, additive); break;
                        case 36: decayTc = Combine(decayTc, val, additive); break;
                        case 37: sustainCb = Combine(sustainCb, val, additive); break;
                        case 38: releaseTc = Combine(releaseTc, val, additive); break;
                    }
                }
            }

            private static short Combine(short current, short delta, bool additive) =>
                additive ? (short)Mathf.Clamp(current + delta, -32768, 32767) : delta;

            private static float TimecentsToSeconds(short tc) =>
                tc <= -12000 ? 0f : Mathf.Pow(2f, tc / 1200f);

            private static float SustainCentibelsToLinear(short cb) =>
                cb <= 0 ? 1f : cb >= 960 ? 0f : Mathf.Pow(10f, -cb / 200f);

            private static bool MatchFourCc(byte[] b, int off, char c0, char c1, char c2, char c3) =>
                off + 4 <= b.Length && b[off] == c0 && b[off + 1] == c1 && b[off + 2] == c2 && b[off + 3] == c3;

            private static int ReadInt32(byte[] b, int off) =>
                b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24);

            private static int ReadUInt16(byte[] b, int off) =>
                b[off] | (b[off + 1] << 8);
        }
    }
}
