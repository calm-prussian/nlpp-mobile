using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace LovePlus.Content
{
    /// <summary>
    /// Pure, deterministic reproduction of 3DS RecognitionVoiceThread (FUN_006bdb2c):
    /// - 16 ms tick cadence (256 samples @ 16 kHz)
    /// - tickLevel = mean(|trunc(sample_i16 / 96)|) in [0..341]
    /// - 10-frame ring buffer ReadVolume10() = abs((int)(sum10 * 0.1f)) (FUN_006be8f4)
    /// - 3-frame ring buffer ReadVolume3() = abs(sum3 / 3) (FUN_006be960)
    /// Plus sensitivity scaling (1..4) and optional mobile anti-AGC breath turbulence sustain assist.
    /// </summary>
    public sealed class LovePlus3dsMicProcessor
    {
        public const int TargetSampleRate = 16000;
        public const int FrameSamples16k = 256; // 16 ms @ 16,000 Hz
        public const int MaxNativeVolume = 341;
        public const int BlowThreshold = 20;

        private readonly int[] ring10 = new int[10];
        private readonly int[] ring3 = new int[3];
        private readonly int[] historyChronological = new int[10];
        private readonly float[] partialFrame = new float[FrameSamples16k];

        private int partialCount;
        private int cursor10;
        private int cursor3;
        private int breathSustainFramesRemaining;
        private int sensitivity = 2;

        public bool EnableMobileBreathSustainAssist { get; set; } = true;

        public int Sensitivity
        {
            get => sensitivity;
            set => sensitivity = Mathf.Clamp(value, 1, 4);
        }

        public int LastTickVolume { get; private set; }
        public long ProcessedFrames { get; private set; }

        public event Action<float[], int, int> FrameProcessed;

        public static float GainForSensitivity(int level)
        {
            switch (Mathf.Clamp(level, 1, 4))
            {
                case 1: return 0.65f;
                case 2: return 1.00f;
                case 3: return 1.55f;
                case 4: return 2.30f;
                default: return 1.00f;
            }
        }

        public void Reset()
        {
            Array.Clear(ring10, 0, ring10.Length);
            Array.Clear(ring3, 0, ring3.Length);
            Array.Clear(historyChronological, 0, historyChronological.Length);
            partialCount = 0;
            cursor10 = 0;
            cursor3 = 0;
            breathSustainFramesRemaining = 0;
            LastTickVolume = 0;
            ProcessedFrames = 0;
        }

        public void PushSamples(float[] samples, int offset, int count)
        {
            if (samples == null || count <= 0)
                return;

            var end = Math.Min(samples.Length, offset + count);
            var idx = Math.Max(0, offset);
            while (idx < end)
            {
                var space = FrameSamples16k - partialCount;
                var take = Math.Min(space, end - idx);
                Array.Copy(samples, idx, partialFrame, partialCount, take);
                partialCount += take;
                idx += take;

                if (partialCount == FrameSamples16k)
                {
                    ProcessFullFrame(partialFrame, FrameSamples16k);
                    partialCount = 0;
                }
            }
        }

        public void PushRawTickVolume(int tickVolume)
        {
            var clamped = Mathf.Clamp(tickVolume, 0, MaxNativeVolume);
            RecordTickVolume(clamped);
        }

        private void ProcessFullFrame(float[] frame, int count)
        {
            var gain = GainForSensitivity(sensitivity);
            long absQuotientSum = 0;
            int zeroCrossings = 0;
            float prev = frame[0];
            double diffEnergy = 0.0;
            double totalEnergy = 0.0;

            for (var i = 0; i < count; i++)
            {
                var scaled = frame[i] * gain * 32767f;
                int pcm16;
                if (scaled >= 32767f) pcm16 = 32767;
                else if (scaled <= -32768f) pcm16 = -32768;
                else pcm16 = (int)Math.Round(scaled);

                // Exact 3DS RecognitionVoiceThread integer division toward zero by 96.
                var q = pcm16 / 96;
                absQuotientSum += q >= 0 ? q : -q;

                var cur = frame[i];
                totalEnergy += cur * cur;
                if (i > 0)
                {
                    if ((cur >= 0f && prev < 0f) || (cur < 0f && prev >= 0f))
                        zeroCrossings++;
                    var d = cur - prev;
                    diffEnergy += d * d;
                }
                prev = cur;
            }

            var rawTick = (int)(absQuotientSum / count);
            var effectiveTick = ApplyBreathSustainAssist(rawTick, zeroCrossings, count, diffEnergy, totalEnergy);
            RecordTickVolume(effectiveTick);
            FrameProcessed?.Invoke(frame, count, rawTick);
        }

        private int ApplyBreathSustainAssist(int rawTick, int zeroCrossings, int count, double diffEnergy, double totalEnergy)
        {
            if (!EnableMobileBreathSustainAssist)
                return rawTick;

            if (rawTick < 5)
            {
                breathSustainFramesRemaining = 0;
                return rawTick;
            }

            var zcr = count > 1 ? (float)zeroCrossings / (count - 1) : 0f;
            var hfRatio = totalEnergy > 1e-8 ? (float)(diffEnergy / totalEnergy) : 0f;
            var looksLikeTurbulentBreath = zcr >= 0.11f && zcr <= 0.62f && hfRatio >= 0.18f;

            if (rawTick >= 18 && looksLikeTurbulentBreath)
            {
                // Arm up to ~2.2 seconds (138 x 16ms frames) while continuous airflow persists.
                breathSustainFramesRemaining = 138;
                return rawTick;
            }

            if (breathSustainFramesRemaining > 0)
            {
                breathSustainFramesRemaining--;
                if (looksLikeTurbulentBreath && rawTick >= 6)
                {
                    var boosted = Mathf.RoundToInt(rawTick * 2.5f);
                    return Mathf.Clamp(Math.Max(rawTick, Math.Min(boosted, 26)), 0, MaxNativeVolume);
                }
            }

            return rawTick;
        }

        private void RecordTickVolume(int tickVolume)
        {
            var clamped = Mathf.Clamp(tickVolume, 0, MaxNativeVolume);
            LastTickVolume = clamped;

            ring10[cursor10] = clamped;
            cursor10 = (cursor10 + 1) % ring10.Length;

            ring3[cursor3] = clamped;
            cursor3 = (cursor3 + 1) % ring3.Length;

            Array.Copy(historyChronological, 1, historyChronological, 0, historyChronological.Length - 1);
            historyChronological[historyChronological.Length - 1] = clamped;
            ProcessedFrames++;
        }

        /// <summary>FUN_006be8f4: 10-frame (~160 ms) moving average used by Dream, Travel Dream, and Photography.</summary>
        public int ReadVolume10()
        {
            var sum = 0;
            for (var i = 0; i < ring10.Length; i++)
                sum += ring10[i];
            return Math.Abs((int)(sum * 0.1f));
        }

        /// <summary>FUN_006be960: 3-frame (~48 ms) moving average used by the Sound Test meter.</summary>
        public int ReadVolume3()
        {
            var sum = 0;
            for (var i = 0; i < ring3.Length; i++)
                sum += ring3[i];
            return Math.Abs(sum / 3);
        }

        public int[] CopyAmplitudeHistory10()
        {
            var copy = new int[10];
            Array.Copy(historyChronological, copy, 10);
            return copy;
        }
    }

    /// <summary>
    /// Lightweight 16 kHz utterance VAD segmenter with 240 ms pre-roll and 350 ms trailing silence pad.
    /// </summary>
    public sealed class LovePlusSpeechVadSegmenter
    {
        private const int FrameSize = LovePlus3dsMicProcessor.FrameSamples16k; // 256 samples = 16 ms
        private const int PreRollFrames = 15;       // 240 ms pre-roll so initial plosives are kept
        private const int OnsetConfirmFrames = 3;   // 48 ms above threshold to enter speech
        private const int MinSpeechFrames = 14;             // 224 ms minimum voiced duration
        private const int MinProminentExclamationFrames = 8; // 128 ms crisp startle exclamation ('ワ!' / '哇!')
        private const int ShortCommandSilenceFrames = 14;   // 224 ms adaptive tail silence for <= 1.04 s commands
        private const int TrailingSilenceFrames = 22;       // 352 ms silence closes longer utterances
        private const int MaxShortCommandVoicedFrames = 65; // ~1.04 s voiced command ceiling
        private const int MaxUtteranceFrames = 220; // 3.52 s maximum utterance window
        private const int PostUtteranceCooldownFrames = 20; // 320 ms anti-echo/BGM cooldown

        private readonly float[][] preRoll = new float[PreRollFrames][];
        private readonly List<float> activeUtterance = new List<float>(FrameSize * MaxUtteranceFrames);

        private int preRollWrite;
        private int preRollFilled;
        private bool inSpeech;
        private int consecutiveActive;
        private int consecutiveQuiet;
        private int voicedFramesInUtterance;
        private int totalFramesInUtterance;
        private int peakTickInUtterance;
        private int cooldownFramesRemaining;
        private float adaptiveNoiseFloor = 3.5f;

        public event Action<float[], int> UtteranceCompleted;

        public bool IsInSpeech => inSpeech;
        public int LastCompletedPeakTick { get; private set; }

        public LovePlusSpeechVadSegmenter()
        {
            for (var i = 0; i < PreRollFrames; i++)
                preRoll[i] = new float[FrameSize];
        }

        public void Reset()
        {
            preRollWrite = 0;
            preRollFilled = 0;
            inSpeech = false;
            consecutiveActive = 0;
            consecutiveQuiet = 0;
            voicedFramesInUtterance = 0;
            totalFramesInUtterance = 0;
            peakTickInUtterance = 0;
            LastCompletedPeakTick = 0;
            cooldownFramesRemaining = 0;
            activeUtterance.Clear();
            adaptiveNoiseFloor = 3.5f;
        }

        public void ProcessFrame(float[] frame256, int count, int rawTickVolume)
        {
            if (frame256 == null || count <= 0)
                return;

            // Allow onset threshold to scale up to 72 when phone loudspeaker BGM elevates
            // the ambient noise floor, preventing non-stop background Whisper loops.
            var onsetThreshold = Mathf.Clamp(Math.Max(9f, adaptiveNoiseFloor * 2.4f), 9f, 72f);
            var sustainThreshold = Mathf.Max(5.5f, onsetThreshold * 0.68f);

            if (!inSpeech)
            {
                if (rawTickVolume < onsetThreshold)
                    adaptiveNoiseFloor = Mathf.Lerp(adaptiveNoiseFloor, rawTickVolume, 0.04f);
                else
                    adaptiveNoiseFloor = Mathf.Lerp(adaptiveNoiseFloor, Mathf.Min(rawTickVolume, 36f), 0.008f);

                Array.Copy(frame256, 0, preRoll[preRollWrite], 0, Math.Min(count, FrameSize));
                preRollWrite = (preRollWrite + 1) % PreRollFrames;
                if (preRollFilled < PreRollFrames)
                    preRollFilled++;

                if (cooldownFramesRemaining > 0)
                {
                    cooldownFramesRemaining--;
                    consecutiveActive = 0;
                    return;
                }

                if (rawTickVolume >= onsetThreshold)
                {
                    consecutiveActive++;
                    if (consecutiveActive >= OnsetConfirmFrames)
                    {
                        BeginUtteranceFromPreRoll(rawTickVolume);
                    }
                }
                else
                {
                    consecutiveActive = 0;
                }
                return;
            }

            AppendSamples(frame256, count);
            totalFramesInUtterance++;
            if (rawTickVolume > peakTickInUtterance)
                peakTickInUtterance = rawTickVolume;

            if (rawTickVolume >= sustainThreshold)
            {
                voicedFramesInUtterance++;
                consecutiveQuiet = 0;
            }
            else
            {
                consecutiveQuiet++;
            }

            var minRequiredFrames = peakTickInUtterance >= Math.Max(22f, adaptiveNoiseFloor * 3.6f)
                ? MinProminentExclamationFrames
                : MinSpeechFrames;
            var requiredSilence =
                voicedFramesInUtterance >= minRequiredFrames &&
                voicedFramesInUtterance <= MaxShortCommandVoicedFrames &&
                rawTickVolume <= adaptiveNoiseFloor * 1.4f
                    ? ShortCommandSilenceFrames
                    : TrailingSilenceFrames;
            if (consecutiveQuiet >= requiredSilence || totalFramesInUtterance >= MaxUtteranceFrames)
            {
                FinishUtterance();
            }
        }

        public void FlushIfSpeaking()
        {
            if (inSpeech)
                FinishUtterance();
        }

        private void BeginUtteranceFromPreRoll(int initialPeak)
        {
            inSpeech = true;
            consecutiveQuiet = 0;
            voicedFramesInUtterance = consecutiveActive;
            totalFramesInUtterance = preRollFilled;
            peakTickInUtterance = initialPeak;
            activeUtterance.Clear();

            var start = (preRollWrite - preRollFilled + PreRollFrames) % PreRollFrames;
            for (var i = 0; i < preRollFilled; i++)
            {
                var slot = (start + i) % PreRollFrames;
                AppendSamples(preRoll[slot], FrameSize);
            }
            preRollFilled = 0;
            preRollWrite = 0;
            consecutiveActive = 0;
        }

        private void FinishUtterance()
        {
            var minProminence = Math.Max(13f, adaptiveNoiseFloor * 2.6f);
            var minRequiredFrames = peakTickInUtterance >= Math.Max(22f, adaptiveNoiseFloor * 3.6f)
                ? MinProminentExclamationFrames
                : MinSpeechFrames;
            var valid = voicedFramesInUtterance >= minRequiredFrames &&
                        activeUtterance.Count >= FrameSize * minRequiredFrames &&
                        peakTickInUtterance >= minProminence;
            float[] payload = null;
            if (valid)
            {
                LastCompletedPeakTick = peakTickInUtterance;
                // Pre-roll (240 ms) and trailing silence (224-352 ms) are already inside activeUtterance;
                // add a compact 100 ms digital-zero guard without diluting utterance RMS energy.
                const int frontPad = 1600;
                const int backPad = 1600;
                payload = new float[frontPad + activeUtterance.Count + backPad];
                activeUtterance.CopyTo(0, payload, frontPad, activeUtterance.Count);
                cooldownFramesRemaining = PostUtteranceCooldownFrames;
            }

            inSpeech = false;
            consecutiveActive = 0;
            consecutiveQuiet = 0;
            voicedFramesInUtterance = 0;
            totalFramesInUtterance = 0;
            peakTickInUtterance = 0;
            activeUtterance.Clear();

            if (payload != null)
                UtteranceCompleted?.Invoke(payload, payload.Length);
        }

        private void AppendSamples(float[] src, int count)
        {
            for (var i = 0; i < count; i++)
                activeUtterance.Add(src[i]);
        }
    }

    /// <summary>
    /// Demand-driven Unity microphone capture + offline ASR coordinator.
    /// Hardware Microphone.Start is only active while at least one gameplay/settings lease is open.
    /// </summary>
    public sealed class LovePlusMicrophoneService : IDisposable
    {
        public sealed class Lease : IDisposable
        {
            private LovePlusMicrophoneService owner;
            public bool NeedBlow { get; set; }
            public bool NeedSpeech { get; set; }
            public string JapanesePrompt { get; set; }
            public string ChinesePrompt { get; set; }
            public string Tag { get; }

            internal Lease(LovePlusMicrophoneService owner, string tag, bool needBlow, bool needSpeech, string jaPrompt, string zhPrompt)
            {
                this.owner = owner;
                Tag = tag ?? string.Empty;
                NeedBlow = needBlow;
                NeedSpeech = needSpeech;
                JapanesePrompt = jaPrompt;
                ChinesePrompt = zhPrompt;
            }

            public void Dispose()
            {
                var target = owner;
                owner = null;
                target?.ReleaseLease(this);
            }
        }

        private const int ClipLengthSeconds = 4;
        private const int MaxCatchupSamples = LovePlus3dsMicProcessor.TargetSampleRate / 2;
        public const double HardwareCaptureGraceSeconds = 15.0;
        private const double PlaybackVoiceHoldoffSeconds = 2.0;
        private const double LoudspeakerEchoTailSeconds = 0.18;
        private const double SystemMicrophoneCacheSeconds = 5.0;

        private static bool cachedHasSystemMicrophone;
        private static double nextSystemMicrophoneCheckAt = -1.0;

        private readonly List<Lease> leases = new List<Lease>();
        // Keep GetData scratch compact (1024 floats = 4 KB instead of 64 KB) because
        // Unity AudioClip.GetData always copies the entire array length from FMOD.
        private readonly float[] readScratch = new float[1024];
        private readonly float[] resampleScratch = new float[1024];

        private AudioClip recordingClip;
        private string activeDeviceName;
        private int lastSamplePosition;
        private int lastPolledFrame = -1;
        private bool hardwareCapturing;
        private bool hadActiveProcessingDemand;
        private double hardwareReleaseDeadline;
        private double lastPlaybackVoiceBusyAt = -100.0;
        private double resamplePhase;
        private float lastMonoSample;
        private bool hasLastMonoSample;
        private bool applicationPaused;
        private bool androidPermissionRequested;
        private int? syntheticBlowOverride;

        public LovePlus3dsMicProcessor Processor { get; } = new LovePlus3dsMicProcessor();
        public LovePlusSpeechVadSegmenter Vad { get; } = new LovePlusSpeechVadSegmenter();
        public LovePlusOfflineAsrEngine Asr { get; } = new LovePlusOfflineAsrEngine();

        /// <summary>
        /// Optional callback reporting whether heroine voice audio is currently playing out of the loudspeaker.
        /// Used both to gate VAD against loudspeaker self-echo and to defer Microphone.End teardown until speech ends.
        /// </summary>
        public Func<bool> IsPlaybackVoiceBusy { get; set; }

        public bool EnableBlowSetting { get; set; } = true;
        public bool EnableVoiceSetting { get; set; } = true;
        public bool DisableHardwareMicrophoneForTests { get; set; }

        public static bool HasCachedSystemMicrophone(bool forceRefresh = false)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (!forceRefresh && nextSystemMicrophoneCheckAt >= 0.0 && now < nextSystemMicrophoneCheckAt)
                return cachedHasSystemMicrophone;

            try
            {
                var devices = Microphone.devices;
                cachedHasSystemMicrophone = devices != null && devices.Length > 0;
            }
            catch
            {
                cachedHasSystemMicrophone = false;
            }
            nextSystemMicrophoneCheckAt = now + SystemMicrophoneCacheSeconds;
            return cachedHasSystemMicrophone;
        }

        public static void InvalidateSystemMicrophoneCache() => nextSystemMicrophoneCheckAt = -1.0;

        public bool IsHardwareCapturing => hardwareCapturing;
        public bool IsHardwareLoudspeakerEchoActive => hardwareCapturing && IsLoudspeakerVoiceEchoActive();

        public bool HasAnySpeechLease
        {
            get
            {
                if (!EnableVoiceSetting) return false;
                for (var i = 0; i < leases.Count; i++)
                    if (leases[i].NeedSpeech) return true;
                return false;
            }
        }

        public bool HasAnyBlowLease
        {
            get
            {
                if (!EnableBlowSetting) return false;
                for (var i = 0; i < leases.Count; i++)
                    if (leases[i].NeedBlow) return true;
                return false;
            }
        }

        public bool HasActiveLeaseWithTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            for (var i = 0; i < leases.Count; i++)
                if (string.Equals(leases[i].Tag, tag, StringComparison.Ordinal)) return true;
            return false;
        }

        public LovePlusMicrophoneService()
        {
            Processor.FrameProcessed += OnProcessorFrame;
            Vad.UtteranceCompleted += OnVadUtteranceCompleted;
        }

        public int Sensitivity
        {
            get => Processor.Sensitivity;
            set => Processor.Sensitivity = value;
        }

        public Lease AcquireLease(string tag, bool needBlow, bool needSpeech, string japanesePrompt = null, string chinesePrompt = null)
        {
            var lease = new Lease(this, tag, needBlow, needSpeech, japanesePrompt, chinesePrompt);
            leases.Add(lease);
            if (needSpeech && EnableVoiceSetting)
                Asr.RequestAsyncLoad();
            RefreshHardwareState();
            return lease;
        }

        private void ReleaseLease(Lease lease)
        {
            if (leases.Remove(lease))
                RefreshHardwareState();
        }

        public void SetApplicationPaused(bool paused)
        {
            if (applicationPaused == paused)
                return;
            applicationPaused = paused;
            if (!paused)
            {
                InvalidateSystemMicrophoneCache();
                Asr.InvalidateModelDiscovery();
            }
            RefreshHardwareState();
        }

        public void SetSyntheticBlowOverride(int? volume) => syntheticBlowOverride = volume;

        public void InjectSyntheticSamples(float[] pcm16kMono, int count)
        {
            if (pcm16kMono == null || count <= 0)
                return;
            Processor.PushSamples(pcm16kMono, 0, Math.Min(count, pcm16kMono.Length));
        }

        public int ReadBlowVolume10()
        {
            if (!EnableBlowSetting && !leases.Exists(l => l.Tag == "settings-meter"))
                return 0;
            if (syntheticBlowOverride.HasValue)
                return Mathf.Clamp(syntheticBlowOverride.Value, 0, LovePlus3dsMicProcessor.MaxNativeVolume);
            return Processor.ReadVolume10();
        }

        public int ReadMeterVolume3()
        {
            if (syntheticBlowOverride.HasValue)
                return Mathf.Clamp(syntheticBlowOverride.Value, 0, LovePlus3dsMicProcessor.MaxNativeVolume);
            return Processor.ReadVolume3();
        }

        /// <summary>
        /// Resolves the native 0..341 speech segment amplitude carried by a completed ASR transcript,
        /// preserving non-zero utterance energy even after VAD trailing silence and background inference.
        /// </summary>
        public int ResolveTranscriptSpeechAmplitude(in LovePlusBilingualTranscript transcript)
        {
            if (transcript.NativePeakVolume > 0)
            {
                var scale = Sensitivity switch
                {
                    0 => 0.65f,
                    1 => 0.82f,
                    2 => 1.00f,
                    3 => 1.28f,
                    _ => 1.65f,
                };
                return Math.Clamp(
                    Mathf.RoundToInt(transcript.NativePeakVolume * scale),
                    1,
                    LovePlus3dsMicProcessor.MaxNativeVolume);
            }
            if (transcript.PeakAmplitude > 0.001f)
            {
                return Math.Clamp(
                    Mathf.RoundToInt(transcript.PeakAmplitude * LovePlus3dsMicProcessor.MaxNativeVolume),
                    1,
                    LovePlus3dsMicProcessor.MaxNativeVolume);
            }
            if (!transcript.HasMeasuredLoudness)
            {
                return Vad.LastCompletedPeakTick > 0
                    ? Math.Clamp(Vad.LastCompletedPeakTick, 1, LovePlus3dsMicProcessor.MaxNativeVolume)
                    : 12;
            }
            return 0;
        }

        public bool HasMicrophonePermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Permission.HasUserAuthorizedPermission(Permission.Microphone);
#else
            return Application.HasUserAuthorization(UserAuthorization.Microphone) || Application.isEditor;
#endif
        }

        public void RequestMicrophonePermissionIfNeeded()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone) && !androidPermissionRequested)
            {
                androidPermissionRequested = true;
                Permission.RequestUserPermission(Permission.Microphone);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
            {
                Application.RequestUserAuthorization(UserAuthorization.Microphone);
            }
#endif
        }

        public void Tick()
        {
            if (Application.isPlaying)
            {
                var frame = Time.frameCount;
                if (frame == lastPolledFrame)
                    return;
                lastPolledFrame = frame;
            }

            RefreshHardwareState();
            if (!hardwareCapturing || recordingClip == null)
                return;

            var currentPos = Microphone.GetPosition(activeDeviceName);
            if (currentPos < 0 || currentPos == lastSamplePosition)
                return;

            // During the hardware keep-alive grace window (no active lease wants blow/speech/meter),
            // advance the read cursor without copying FMOD buffers or running VAD.
            if (!hadActiveProcessingDemand)
            {
                lastSamplePosition = currentPos;
                return;
            }

            if (IsPlaybackVoiceBusy?.Invoke() == true)
                lastPlaybackVoiceBusyAt = Time.realtimeSinceStartupAsDouble;

            var clipSamples = recordingClip.samples;
            if (clipSamples <= 0)
                return;

            var available = currentPos >= lastSamplePosition
                ? currentPos - lastSamplePosition
                : (clipSamples - lastSamplePosition) + currentPos;

            var clipFreq = recordingClip.frequency > 0
                ? recordingClip.frequency
                : LovePlus3dsMicProcessor.TargetSampleRate;
            // Cap per-tick catchup to 0.5s at the actual hardware clip sample rate to avoid stalls after frame hitches.
            var maxCatchup = Math.Max(MaxCatchupSamples, clipFreq / 2);
            var maxRead = Math.Min(available, maxCatchup);
            if (available > maxRead)
                lastSamplePosition = (currentPos - maxRead + clipSamples) % clipSamples;

            var channels = Math.Max(1, recordingClip.channels);
            var maxFramesPerChunk = Math.Max(1, readScratch.Length / channels);
            var remaining = Math.Min(available, maxRead);
            while (remaining > 0)
            {
                var chunk = Math.Min(remaining, Math.Min(maxFramesPerChunk, clipSamples - lastSamplePosition));
                if (!recordingClip.GetData(readScratch, lastSamplePosition))
                    break;

                if (channels > 1)
                {
                    for (var i = 0; i < chunk; i++)
                        readScratch[i] = readScratch[i * channels];
                }

                PushMonoChunkAtTargetRate(readScratch, chunk, clipFreq);

                lastSamplePosition = (lastSamplePosition + chunk) % clipSamples;
                remaining -= chunk;
            }
        }

        private void PushMonoChunkAtTargetRate(float[] monoSamples, int count, int sourceRate)
        {
            if (count <= 0)
                return;
            if (sourceRate <= 0 || sourceRate == LovePlus3dsMicProcessor.TargetSampleRate)
            {
                Processor.PushSamples(monoSamples, 0, count);
                return;
            }

            var step = (double)sourceRate / LovePlus3dsMicProcessor.TargetSampleRate;
            var outCount = 0;
            while (resamplePhase < count)
            {
                var baseIdx = (int)resamplePhase;
                var frac = (float)(resamplePhase - baseIdx);
                float s0;
                float s1;
                if (baseIdx < 0)
                {
                    s0 = hasLastMonoSample ? lastMonoSample : monoSamples[0];
                    s1 = monoSamples[0];
                }
                else
                {
                    s0 = monoSamples[baseIdx];
                    s1 = baseIdx + 1 < count ? monoSamples[baseIdx + 1] : s0;
                }

                resampleScratch[outCount++] = s0 + (s1 - s0) * frac;
                if (outCount == resampleScratch.Length)
                {
                    Processor.PushSamples(resampleScratch, 0, outCount);
                    outCount = 0;
                }
                resamplePhase += step;
            }

            resamplePhase -= count;
            lastMonoSample = monoSamples[count - 1];
            hasLastMonoSample = true;
            if (outCount > 0)
                Processor.PushSamples(resampleScratch, 0, outCount);
        }

        public void RefreshHardwareState()
        {
            var wantMeter = false;
            var hasBlowLease = false;
            var hasSpeechLease = false;
            for (var i = 0; i < leases.Count; i++)
            {
                var l = leases[i];
                if (string.Equals(l.Tag, "settings-meter", StringComparison.Ordinal)) wantMeter = true;
                if (l.NeedBlow) hasBlowLease = true;
                if (l.NeedSpeech) hasSpeechLease = true;
            }
            var wantBlow = hasBlowLease && (EnableBlowSetting || wantMeter);
            var wantSpeech = hasSpeechLease && EnableVoiceSetting && (Asr.IsReady || Asr.IsLoading);
            var activeDemand = !DisableHardwareMicrophoneForTests && !applicationPaused && (wantBlow || wantSpeech || wantMeter);
            var now = Time.realtimeSinceStartupAsDouble;

            if (!activeDemand)
            {
                if (hadActiveProcessingDemand)
                {
                    hadActiveProcessingDemand = false;
                    Processor.Reset();
                    Vad.Reset();
                }

                var forceImmediateStop = DisableHardwareMicrophoneForTests ||
                                         applicationPaused ||
                                         (!EnableBlowSetting && !EnableVoiceSetting);
                if (forceImmediateStop)
                {
                    StopHardwareCapture();
                    return;
                }

                if (hardwareCapturing)
                {
                    if (IsPlaybackVoiceBusy?.Invoke() == true)
                    {
                        lastPlaybackVoiceBusyAt = now;
                        if (hardwareReleaseDeadline < now + PlaybackVoiceHoldoffSeconds)
                            hardwareReleaseDeadline = now + PlaybackVoiceHoldoffSeconds;
                    }

                    if (now >= hardwareReleaseDeadline)
                        StopHardwareCapture();
                }
                return;
            }

            hardwareReleaseDeadline = now + HardwareCaptureGraceSeconds;
            if (hardwareCapturing)
            {
                if (!hadActiveProcessingDemand)
                {
                    hadActiveProcessingDemand = true;
                    Processor.Reset();
                    Vad.Reset();
                    resamplePhase = 0.0;
                    hasLastMonoSample = false;
                    if (recordingClip != null)
                    {
                        var pos = Microphone.GetPosition(activeDeviceName);
                        if (pos >= 0)
                            lastSamplePosition = pos;
                    }
                }
                return;
            }

            RequestMicrophonePermissionIfNeeded();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
                return;
#endif

            if (!HasCachedSystemMicrophone())
                return;

            activeDeviceName = null; // Default system microphone
            try
            {
                recordingClip = Microphone.Start(activeDeviceName, true, ClipLengthSeconds, LovePlus3dsMicProcessor.TargetSampleRate);
                if (recordingClip != null)
                {
                    lastSamplePosition = 0;
                    resamplePhase = 0.0;
                    hasLastMonoSample = false;
                    Processor.Reset();
                    Vad.Reset();
                    hardwareCapturing = true;
                    hadActiveProcessingDemand = true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[LovePlusMic] Failed to start microphone: " + ex.Message);
                StopHardwareCapture();
            }
        }

        private void StopHardwareCapture()
        {
            if (hardwareCapturing)
            {
                try
                {
                    if (Microphone.IsRecording(activeDeviceName))
                        Microphone.End(activeDeviceName);
                }
                catch
                {
                }
            }
            if (recordingClip != null)
            {
                UnityEngine.Object.Destroy(recordingClip);
                recordingClip = null;
            }
            hardwareCapturing = false;
            hadActiveProcessingDemand = false;
            hardwareReleaseDeadline = 0.0;
            resamplePhase = 0.0;
            hasLastMonoSample = false;
            lastSamplePosition = 0;
            Processor.Reset();
            Vad.Reset();
        }

        private bool IsLoudspeakerVoiceEchoActive()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (IsPlaybackVoiceBusy?.Invoke() == true)
            {
                lastPlaybackVoiceBusyAt = now;
                return true;
            }
            return now - lastPlaybackVoiceBusyAt < LoudspeakerEchoTailSeconds;
        }

        private void OnProcessorFrame(float[] frame, int count, int rawTickVolume)
        {
            if (!HasAnySpeechLease)
            {
                if (Vad.IsInSpeech)
                    Vad.Reset();
                return;
            }
            if (hardwareCapturing && IsLoudspeakerVoiceEchoActive())
            {
                if (Vad.IsInSpeech)
                    Vad.Reset();
                return;
            }
            Vad.ProcessFrame(frame, count, rawTickVolume);
        }

        private void OnVadUtteranceCompleted(float[] pcm16k, int count)
        {
            if (!HasAnySpeechLease)
                return;

            string jaPrompt = null;
            string zhPrompt = null;
            for (var i = leases.Count - 1; i >= 0; i--)
            {
                var l = leases[i];
                if (!l.NeedSpeech)
                    continue;
                if (string.IsNullOrEmpty(jaPrompt) && !string.IsNullOrEmpty(l.JapanesePrompt))
                    jaPrompt = l.JapanesePrompt;
                if (string.IsNullOrEmpty(zhPrompt) && !string.IsNullOrEmpty(l.ChinesePrompt))
                    zhPrompt = l.ChinesePrompt;
            }
            Asr.SubmitUtterance(pcm16k, count, jaPrompt, zhPrompt);
        }

        public void Dispose()
        {
            leases.Clear();
            StopHardwareCapture();
            Asr.Dispose();
        }
    }
}
