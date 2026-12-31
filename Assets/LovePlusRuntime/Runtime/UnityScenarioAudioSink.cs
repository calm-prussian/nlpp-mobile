using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Networking;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Portable AudioSource implementation for recovered SDNM selectors. It
    /// schedules every layer at one DSP timestamp and preserves intro/loop
    /// splits rather than relying on imprecise coroutine restarts.
    /// </summary>
    public sealed partial class UnityScenarioAudioSink : MonoBehaviour,
        IScenarioAudioSink,
        IScenarioBackgroundMusicState,
        IScenarioResolvedAudioSink,
        IScenarioTicketCompletionSource
    {
        private sealed class PlaybackGroup
        {
            public uint Selector;
            public LovePlusSoundArchivePlayerRules.Binding? ArchivePlayer;
            public long PlaybackOrder;
            public string Name;
            public ScenarioAudioBus RequestedBus;
            public ScenarioAudioBus Bus;
            public float ArchiveGain;
            public float NativeVolumeGain = 1f, NativeVolumeFrom = 1f;
            public readonly LovePlusNativeSoundEnvelope NativeVolumeEnvelope = new LovePlusNativeSoundEnvelope();
            public short NativeVolumeFrames;
            public double NativeVolumeStartedDsp, NativeVolumeDurationSeconds;
            public int PendingLoads;
            public bool Stopped;
            public bool HasLoop;
            public bool FrameSynchronized;
            public bool TransientUiEffect;
            public short NativeFadeInFrames;
            public readonly LovePlusNativeSoundEnvelope NativeStartEnvelope = new LovePlusNativeSoundEnvelope();
            public double NativeStartEnvelopeDsp = double.NaN;
            public bool NativeStartEnvelopeUpdating;
            public double ScheduledEndDsp;
            public double StopReleaseDsp;
            public readonly List<AudioSource> Sources = new List<AudioSource>();
            public readonly List<AudioClip> Clips = new List<AudioClip>();
            public readonly Dictionary<AudioSource, float> SourceGains =
                new Dictionary<AudioSource, float>();
            public readonly Dictionary<AudioSource, float> ReleaseGains = new Dictionary<AudioSource, float>();
            public readonly List<IntroLoopSegment> IntroLoopSegments = new List<IntroLoopSegment>();
            public readonly List<PortableNoteVoice> PortableVoices = new List<PortableNoteVoice>();
            public readonly List<IDisposable> Disposables = new List<IDisposable>();
            public int DeviceResetReloadToken;

            public bool IsComplete(double dspTime) =>
                Stopped ? dspTime >= StopReleaseDsp :
                PendingLoads == 0 && !HasLoop && dspTime >= ScheduledEndDsp;
        }

        private sealed class IntroLoopSegment
        {
            public AudioSource IntroSource;
            public AudioSource LoopSource;
            public double StartedSoundClockSeconds;
            public double IntroDurationSeconds;
            public double LoopDurationSeconds;
            public string IntroAssetPath;
            public string LoopAssetPath;
            public bool IntroPrebaked;
            public bool LoopPrebaked;
            public bool UsesRuntimeCreatedClips;
        }

        private sealed class TrackPitchPoint
        {
            public double DspTime;
            public float BendSemitones;
        }

        private sealed class PortableNoteVoice
        {
            public AudioSource Source;
            public PortableTrackState Track;
            public int ExclusiveClass;
            public float BaseGain;
            public float BasePitch;
            public double StartDsp;
            public double NoteOffDsp;
            public double ActualStopDsp;
            public LovePlusSf2Articulation Articulation;
            public float SweepSemitones;
        }

        private const double ChainedScheduleLookaheadSeconds = 0.055;

        private sealed class CachedSoundFont
        {
            public LovePlusSoundFontPcm Pcm;
            public LovePlusRandomSoundFontData BindingSource;
            public Dictionary<(int, int, int), LovePlusRandomSampleBindingData> Bindings;
            public HashSet<int> ValidPrograms;
        }

        private enum RandomContractFailureKind
        {
            None,
            LoadFailed,
            InvalidContract,
        }

        private sealed class RandomContractLoadResult
        {
            public LovePlusRandomAudioRuntimeDocument Document;
            public RandomContractFailureKind FailureKind;
            public string ErrorDetail;
        }

        private readonly Dictionary<string, CachedSoundFont> cachedSoundFonts =
            new Dictionary<string, CachedSoundFont>(StringComparer.Ordinal);
        private System.Threading.Tasks.Task<RandomContractLoadResult> randomRuntimeDocumentTask;
        private int randomRuntimeDocumentTaskGeneration = -1;

        private sealed class WaitRecord
        {
            public ScenarioAudioWaitKind Kind;
        }

        private sealed class LoadedRandomAsset
        {
            public int VariantIndex;
            public LovePlusAudioLayerData Layer;
            public LovePlusAudioAssetData Asset;
            public AudioClip Clip;
            public bool PrebakedGain;
        }

        private sealed class ScheduledLoopSource
        {
            public AudioSource Source;
            public double ReusableAfterDsp;
            public bool PrebakedGain;
        }

        private sealed class PortableTrackState
        {
            public int Program;
            public int Volume = 127;
            public int Expression = 127;
            public int Pan = 64;
            public int Transpose;
            public int PitchBend;
            public int PitchBendRange = 2;
            public int? AttackOverride;
            public int? DecayOverride;
            public int? SustainOverride;
            public int? ReleaseOverride;
            public int VibratoDepth;
            public int VibratoRate = 64;
            public int VibratoDelayTicks;
            public int SweepPitch;
            public readonly List<TrackPitchPoint> PitchAutomation = new List<TrackPitchPoint>();

            public float EvaluateBendSemitones(double dspTime)
            {
                if (PitchAutomation.Count == 0)
                    return (float)(PitchBend / 128.0 * PitchBendRange);
                var current = PitchAutomation[0].BendSemitones;
                for (var i = 0; i < PitchAutomation.Count; i++)
                {
                    if (PitchAutomation[i].DspTime > dspTime)
                        break;
                    current = PitchAutomation[i].BendSemitones;
                }
                return current;
            }
        }

        private sealed class PortablePlaybackState
        {
            public double StartDsp;
            public double MaximumEndDsp;
            public int MasterVolume = 127;
            public int TicksPerQuarterNote = 48;
            public readonly Dictionary<int, PortableTrackState> Tracks =
                new Dictionary<int, PortableTrackState>();
            public readonly SortedDictionary<int, int> TempoByTick =
                new SortedDictionary<int, int> { { 0, 120 } };
        }

        [SerializeField] private AudioSource voiceSource;
        private LovePlusAudioDocument document;
        private readonly Dictionary<ScenarioAudioBus, List<PlaybackGroup>> groups =
            new Dictionary<ScenarioAudioBus, List<PlaybackGroup>>();
        private readonly Dictionary<long, WaitRecord> waits = new Dictionary<long, WaitRecord>();
        private readonly Dictionary<ScenarioAudioBus, float> userBusVolumes =
            new Dictionary<ScenarioAudioBus, float>();
        private readonly HashSet<ScenarioAudioBus> modeMutedBuses = new HashSet<ScenarioAudioBus>();
        private int activeFadeCount;
        private uint[] girlBgmArguments = Array.Empty<uint>();
        private uint activeGirlAxis;
        private Func<uint, int?> girlBgmRelationshipProvider;
        private bool useSpotBgm;
        private Func<LovePlusSpotBgmContext> spotBgmContextProvider;
        private bool footstepsActive;
        private uint? activeFootstepSelector;
        private LovePlusRandomAudioRuntimeDocument randomRuntimeDocument;
        private readonly LovePlusBcseqGlobalState bcseqGlobalState =
            new LovePlusBcseqGlobalState();
        private readonly Dictionary<string, AudioClip> cachedUiClips =
            new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly Stack<AudioSource> pooledGeneralSources = new Stack<AudioSource>();
        private readonly HashSet<AudioSource> pooledGeneralSourceRegistry = new HashSet<AudioSource>();
        private readonly Dictionary<AudioSource, int> sourceLeaseEpochs = new Dictionary<AudioSource, int>();
        private readonly Dictionary<uint, double> lastTransientUiTime = new Dictionary<uint, double>();
        private const int MaxPooledGeneralSources = 24;
        private const double TransientUiVoiceStealWindowSeconds = 0.045;
        private uint portableRandomPlaybackCounter;

        private sealed class CachedBgmClipEntry
        {
            public string Key;
            public AudioClip Clip;
            public bool PrebakedGain;
            public long PcmBytes;
            public long LastUsedOrder;
            public int ActiveRefCount;
            public bool PendingDestroy;
        }

        private sealed class BgmClipLease : IDisposable
        {
            private UnityScenarioAudioSink owner;
            private CachedBgmClipEntry entry;

            public BgmClipLease(UnityScenarioAudioSink owner, CachedBgmClipEntry entry)
            {
                this.owner = owner;
                this.entry = entry;
            }

            public void Dispose()
            {
                var targetOwner = owner;
                var targetEntry = entry;
                owner = null;
                entry = null;
                if (targetOwner != null && targetEntry != null)
                    targetOwner.ReleaseBgmClipLease(targetEntry);
            }
        }

        private const int MaxCachedBgmClips = 6;
        private const long MaxCachedBgmPcmBytes = 96L * 1024L * 1024L;
        private readonly Dictionary<string, CachedBgmClipEntry> cachedBgmClips =
            new Dictionary<string, CachedBgmClipEntry>(StringComparer.Ordinal);
        private long cachedBgmUsageClock;

        private static string BuildBgmCacheKey(string assetPath, bool prebakeBgm) =>
            prebakeBgm ? assetPath + "|prebaked" : assetPath;

        private static long EstimateAudioClipPcmBytes(AudioClip clip)
        {
            if (clip == null) return 0L;
            return Math.Max(1L, (long)clip.samples * Math.Max(1, clip.channels) * sizeof(float));
        }

        private bool TryAcquireCachedBgmClip(
            PlaybackGroup group,
            string assetPath,
            bool prebakeBgm,
            out AudioClip clip,
            out bool prebakedGain)
        {
            clip = null;
            prebakedGain = false;
            if (group.Bus != ScenarioAudioBus.BackgroundMusic || string.IsNullOrEmpty(assetPath))
                return false;
            var key = BuildBgmCacheKey(assetPath, prebakeBgm);
            if (!cachedBgmClips.TryGetValue(key, out var entry))
                return false;
            if (entry.Clip == null)
            {
                cachedBgmClips.Remove(key);
                return false;
            }
            entry.LastUsedOrder = ++cachedBgmUsageClock;
            entry.ActiveRefCount++;
            group.Disposables.Add(new BgmClipLease(this, entry));
            clip = entry.Clip;
            prebakedGain = entry.PrebakedGain;
            return true;
        }

        private void RegisterLoadedBgmClip(
            PlaybackGroup group,
            string assetPath,
            AudioClip clip,
            bool prebakedGain)
        {
            if (clip == null) return;
            var key = BuildBgmCacheKey(assetPath, prebakedGain);
            if (cachedBgmClips.TryGetValue(key, out var existing) && existing.Clip != null && !ReferenceEquals(existing.Clip, clip))
            {
                cachedBgmClips.Remove(key);
                if (existing.ActiveRefCount <= 0)
                    Destroy(existing.Clip);
                else
                    existing.PendingDestroy = true;
            }
            var pcmBytes = EstimateAudioClipPcmBytes(clip);
            if (pcmBytes > MaxCachedBgmPcmBytes)
            {
                group.Clips.Add(clip);
                return;
            }
            var entry = new CachedBgmClipEntry
            {
                Key = key,
                Clip = clip,
                PrebakedGain = prebakedGain,
                PcmBytes = pcmBytes,
                LastUsedOrder = ++cachedBgmUsageClock,
                ActiveRefCount = 1,
            };
            cachedBgmClips[key] = entry;
            group.Disposables.Add(new BgmClipLease(this, entry));
            EvictExcessCachedBgmClips(entry);
        }

        private void EvictExcessCachedBgmClips(CachedBgmClipEntry protectedEntry = null)
        {
            while (cachedBgmClips.Count > MaxCachedBgmClips || ComputeCachedBgmBytes() > MaxCachedBgmPcmBytes)
            {
                CachedBgmClipEntry victim = null;
                foreach (var candidate in cachedBgmClips.Values)
                {
                    if (ReferenceEquals(candidate, protectedEntry)) continue;
                    if (victim == null ||
                        (candidate.ActiveRefCount == 0 && victim.ActiveRefCount > 0) ||
                        ((candidate.ActiveRefCount == 0) == (victim.ActiveRefCount == 0) &&
                         candidate.LastUsedOrder < victim.LastUsedOrder))
                    {
                        victim = candidate;
                    }
                }
                if (victim == null) break;
                cachedBgmClips.Remove(victim.Key);
                if (victim.ActiveRefCount <= 0)
                {
                    if (victim.Clip != null) Destroy(victim.Clip);
                    victim.Clip = null;
                }
                else
                {
                    victim.PendingDestroy = true;
                }
            }
        }

        private long ComputeCachedBgmBytes()
        {
            var total = 0L;
            foreach (var entry in cachedBgmClips.Values)
                total += entry.PcmBytes;
            return total;
        }

        private void ReleaseBgmClipLease(CachedBgmClipEntry entry)
        {
            entry.ActiveRefCount = Math.Max(0, entry.ActiveRefCount - 1);
            if (entry.ActiveRefCount == 0 && entry.PendingDestroy)
            {
                if (entry.Clip != null) Destroy(entry.Clip);
                entry.Clip = null;
            }
        }

        private void OnLowMemoryTrimBgmCache()
        {
            if (cachedBgmClips.Count == 0) return;
            var keys = cachedBgmClips.Keys.ToArray();
            for (var i = 0; i < keys.Length; i++)
            {
                if (!cachedBgmClips.TryGetValue(keys[i], out var entry)) continue;
                if (entry.ActiveRefCount <= 0)
                {
                    cachedBgmClips.Remove(keys[i]);
                    if (entry.Clip != null) Destroy(entry.Clip);
                    entry.Clip = null;
                }
            }
        }

        public event Action<ScenarioAudioBus, LovePlusAudioEntryData> PlaybackStarted;
        public event Action<ScenarioAudioBus, uint, string> PlaybackUnavailable;
        public event Action<bool> LipSyncChanged;
        public event Action<bool, IReadOnlyList<uint>> FootstepsChanged;

        public LovePlusAudioDocument Document => document;
        public bool FootstepsActive => footstepsActive;
        public uint? ActiveFootstepSelector => activeFootstepSelector;
        public IReadOnlyList<uint> GirlBgmArguments => girlBgmArguments;
        public bool UseSpotBgm => useSpotBgm;
        public LovePlusSpotBgmResolution LastSpotBgmResolution { get; private set; }
        public uint ActiveGirlAxis => activeGirlAxis;
        public bool IsFading => activeFadeCount > 0;

        public void Initialize(LovePlusAudioDocument audioDocument, AudioSource dialogueVoiceSource)
        {
            if (audioDocument == null) throw new ArgumentNullException(nameof(audioDocument));
            if (document != null) { ResetAtPortableBoundary(); Update(); }
            audioGeneration++;
            ResetPauseClockState();
            backgroundMusic.Initialize();
            soundEffectPool.Reset();
            document = audioDocument;
            voiceSource = dialogueVoiceSource;
            BindBackgroundMusicVoice(dialogueVoiceSource);
            groups.Clear();
            userBusVolumes.Clear();
            modeMutedBuses.Clear();
            foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus)))
            {
                groups.Add(bus, new List<PlaybackGroup>());
                userBusVolumes.Add(bus, 1f);
            }
            waits.Clear();
            activeFadeCount = 0;
            girlBgmArguments = Array.Empty<uint>();
            activeGirlAxis = 0;
            girlBgmRelationshipProvider = null;
            useSpotBgm = false;
            spotBgmContextProvider = null;
            LastSpotBgmResolution = null;
            footstepsActive = false;
            activeFootstepSelector = null;
            randomRuntimeDocument = null;
            randomRuntimeDocumentTask = null;
            randomRuntimeDocumentTaskGeneration = -1;
            bcseqGlobalState.Reset();
            portableRandomPlaybackCounter = 0;
            if (Application.isPlaying)
                StartCoroutine(PrewarmUiEffectClips(audioDocument, audioGeneration, ++uiPrewarmGeneration));
        }

        /// <summary>
        /// Applies the player-facing option volume without replacing a script's
        /// recovered 0..127 bus automation. The two gains remain multiplicative.
        /// </summary>
        public void SetUserVolume(ScenarioAudioBus bus, float volume)
        {
            RequireInitialized();
            var normalized = Mathf.Clamp01(volume);
            userBusVolumes[bus] = normalized;
            foreach (var group in groups.Values.SelectMany(value => value))
            {
                if (group.Bus != bus)
                {
                    continue;
                }
                foreach (var source in group.Sources)
                {
                    if (source == null)
                    {
                        continue;
                    }
                    source.volume = SourceVolume(group, source, AudioSettings.dspTime);
                }
            }
        }

        /// <summary>Task-owned output mute. Playback clocks, waits, script fades
        /// and user volume remain intact while the task disables an audio category.</summary>
        public void SetModeMuted(ScenarioAudioBus bus, bool muted)
        {
            RequireInitialized();
            if (muted) modeMutedBuses.Add(bus); else modeMutedBuses.Remove(bus);
            foreach (var group in groups.Values.SelectMany(value => value))
                if (group.Bus == bus)
                    foreach (var source in group.Sources)
                        if (source != null) source.mute = muted;
        }
        public bool IsModeMuted(ScenarioAudioBus bus) => modeMutedBuses.Contains(bus);

        public float UserVolume(ScenarioAudioBus bus)
        {
            RequireInitialized();
            return userBusVolumes[bus];
        }

        public void Play(
            ScenarioAudioBus bus,
            uint selector,
            IReadOnlyList<uint> arguments)
        {
            PlayCore(bus, selector, arguments, false);
        }

        /// <summary>
        /// An original animation has already reached this cue's frame. Do not
        /// add the generic stream scheduler's 100 ms look-ahead to that cue.
        /// Asset decoding and the device audio buffer can still introduce latency.
        /// </summary>
        public void PlayFrameSynchronizedEffect(uint selector)
        {
            PlayCore(ScenarioAudioBus.SoundEffect, selector, new uint[] { 0, selector }, true);
        }

        /// <summary>
        /// UI feedback shares archive admission and gain with gameplay SE.
        /// It can finish across a page change and does not register a script SE wait.
        /// </summary>
        public void PlayUiEffect(uint selector) =>
            PlayCore(ScenarioAudioBus.SoundEffect, selector, null, true, transientUiEffect: true);

        public void PlayEventMusic(uint selector, bool independent, uint transitionMilliseconds)
        {
            RequireInitialized();
            if (independent)
            {
                Stop(ScenarioAudioBus.BackgroundMusic, new[] { transitionMilliseconds });
                // 6db4b4 uses a general sound handle even for a BGM-named
                // archive entry. Do not route it back into the BGM owner.
                PlayCore(ScenarioAudioBus.SoundEffect, selector, new[] { 0u, selector },
                    false, preserveRequestedBus: true);
                return;
            }
            PlayKeptBackgroundMusic(selector, transitionMilliseconds);
        }

        //Original 6db3f4 captures the current BGM selector before an ItemHome
        //preview. Include pending loads: they are already active sound handles.
        public uint? ActiveBackgroundMusicSelector
        {
            get
            {
                RequireInitialized();
                var current = groups[ScenarioAudioBus.BackgroundMusic].LastOrDefault(group => !group.Stopped);
                return current == null ? (uint?)null : current.Selector;
            }
        }

        //6db3d8 -> 6d9650 checks all sixteen general sound handles.
        public bool HasNativeSoundEffectHandle => soundEffectPool.Slots.Any(slot => slot.Handle != -1);

        public void PlayHomeMusic(uint selector)
        {
            RequireInitialized();
            // Home 4dbd34 -> 6db548(selector, 0, 1, 127, 0): retain the
            // same handle; a replacement releases the old one over 12/60 s.
            PlayKeptBackgroundMusic(selector, 200u);
        }

        private void PlayKeptBackgroundMusic(uint selector, uint transitionMilliseconds)
        {
            // 6da35c keep-if-same tests the owner's selector/handle, not the
            // name of the source event. Pending loads are active handles too.
            if (groups[ScenarioAudioBus.BackgroundMusic].Any(group =>
                !group.Stopped && group.Selector == selector)) return;
            PlayCore(ScenarioAudioBus.BackgroundMusic, selector, new[] { 0u, selector },
                false, replacementFadeMilliseconds: transitionMilliseconds);
        }

        private void PlayCore(
            ScenarioAudioBus bus,
            uint selector,
            IReadOnlyList<uint> arguments,
            bool frameSynchronized,
            bool preserveRequestedBus = false,
            uint? replacementFadeMilliseconds = null,
            bool nativeFootstep = false,
            bool transientUiEffect = false)
        {
            RequireInitialized();
            LovePlusAudioEntryData entry;
            if (selector == 1000 || selector == 1001)
            {
                var dynamicSelector = selector;
                if (!document.TryResolveDynamic(dynamicSelector, activeGirlAxis, out entry))
                {
                    PlaybackUnavailable?.Invoke(
                        bus, dynamicSelector,
                        $"dynamic_girl_bgm_has_no_row_for_girl_{activeGirlAxis}");
                    return;
                }
                selector = entry.selector;
            }
            else if (!document.TryGet(selector, out entry))
            {
                PlaybackUnavailable?.Invoke(bus, selector, "selector_not_in_verified_sdnm_archives");
                return;
            }
            var requestedBus = bus;
            // Retaining a live original handle must not choose another random
            // variant or repeat an intentional-control sequence.
            if (requestedBus == ScenarioAudioBus.BackgroundMusic && backgroundMusic.Keeps(selector, true)) return;
            // General handles do not take ownership of the BGM slot merely
            // because the archive entry has a BGM name/category.
            bus = preserveRequestedBus || requestedBus != ScenarioAudioBus.BackgroundMusic ? requestedBus : ResolvePlaybackBus(requestedBus, entry);
            if (entry.playback_status == "intentional_silence")
            {
                foreach (var write in entry.bcseq_global_writes)
                {
                    bcseqGlobalState.SetOriginalVariable(write.variable, write.value);
                }
                return;
            }
            LovePlusAudioLayerData[] playbackLayers;
            var resampleBoundedControlLoops = false;
            var usePortableSampleScheduler = false;
            if (entry.playback_status == "rendered")
            {
                playbackLayers = entry.layers;
            }
            else if (entry.playback_status == "bounded_random_variants")
            {
                resampleBoundedControlLoops = entry.HasBoundedControlFlowLoopLayer();
                playbackLayers = resampleBoundedControlLoops
                    ? Array.Empty<LovePlusAudioLayerData>()
                    : entry.variants[UnityEngine.Random.Range(0, entry.variants.Length)].layers;
            }
            else if (entry.playback_status == "portable_random_sample_scheduler" ||
                     entry.playback_status == "portable_random_loop_sample_scheduler")
            {
                usePortableSampleScheduler = true;
                playbackLayers = Array.Empty<LovePlusAudioLayerData>();
            }
            else
            {
                PlaybackUnavailable?.Invoke(bus, selector, entry.playback_status);
                return;
            }

            if (Application.isEditor || Debug.isDebugBuild)
            {
                Debug.Log(
                    $"LOVEPLUS_ORIGINAL_AUDIO_ROUTE: requestedBus={requestedBus}, " +
                    $"playbackBus={bus}, selector={entry.selector_hex}, name={entry.name}, " +
                    $"archiveVolume={entry.archive_volume}, archiveGain={entry.ArchiveGain:F6}");
            }

            DispatchAudioRequest(new AudioPlaybackRequest
            {
                Owner = this, Selector = selector, Bus = bus, RequestedBus = requestedBus,
                Entry = entry, Layers = playbackLayers, FrameSynchronized = frameSynchronized,
                ResampleBounded = resampleBoundedControlLoops, PortableScheduler = usePortableSampleScheduler,
                FadeMilliseconds = arguments != null && arguments.Count > 1 ? arguments[0] : 0,
                ReplacementFadeMilliseconds = replacementFadeMilliseconds,
                TransientUiEffect = transientUiEffect,
            }, arguments, nativeFootstep);
        }

        public static ScenarioAudioBus ResolvePlaybackBus(
            ScenarioAudioBus requestedBus,
            LovePlusAudioEntryData entry) =>
            entry != null && string.Equals(
                entry.semantic_family,
                "background_music",
                StringComparison.Ordinal)
                ? ScenarioAudioBus.BackgroundMusic
                : requestedBus;

        public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> arguments)
        {
            RequireInitialized();
            uint Arg(int top, uint fallback) => arguments != null && arguments.Count > top ? arguments[arguments.Count - top - 1] : fallback;
            if (bus == ScenarioAudioBus.SoundEffect)
            {
                if (arguments == null || arguments.Count == 0) return;
                var selector = Arg(0, 0);
                if (selector == 1000 || selector == 1001)
                {
                    if (!document.TryResolveDynamic(selector, activeGirlAxis, out var entry)) return;
                    selector = entry.selector;
                }
                else if (!document.TryGet(selector, out _)) return;
                soundEffectPool.Stop(selector, Arg(1, 500));
            }
            else if (bus == ScenarioAudioBus.Environment) soundEffectPool.StopEnvironment(Arg(0, 500));
            else if (bus == ScenarioAudioBus.BackgroundMusic) backgroundMusic.Stop(Arg(0, 500));
            else StopGroups(groups.Values.SelectMany(value => value).Where(group =>
                group.RequestedBus == bus || group.Bus == bus).ToArray(), arguments != null && arguments.Count > 0 ? arguments[0] : 0);
        }

        public void StopScriptSoundEffects(uint fadeMilliseconds = 0)
        {
            RequireInitialized();
            var frames = LovePlusNativeSoundEffectPool.FadeFrames(fadeMilliseconds);
            foreach (var slot in soundEffectPool.Slots)
            {
                if (slot.State == 4) slot.Clear();
                else if (slot.State == 1)
                {
                    slot.Playback?.Stop(slot.Handle, frames);
                    if (frames <= 0) slot.Clear();
                }
            }
            if (footstepsActive) StopFootsteps(new[] { fadeMilliseconds });
        }

        /// <summary>
        /// Stops sound owned by a standalone portable event when its host UI
        /// crosses an event boundary. The original game normally supplies an
        /// outer scene lifecycle; the demo must not let a loop escape into its
        /// title, summary, or next independently launched scene.
        /// </summary>
        public void ResetAtPortableBoundary()
        {
            RequireInitialized();
            backgroundMusic.Stop(0);
            backgroundMusic.Reset();
            foreach (var values in groups.Values)
            {
                StopGroups(values.Where(group => !group.TransientUiEffect).ToArray(), 0);
            }
            soundEffectPool.Reset();
            waits.Clear();
            if (voiceSource != null)
            {
                UnityScenarioVoicePlayback.Find(voiceSource)?.Retire();
                voiceSource.Stop();
            }
            if (footstepsActive)
            {
                footstepsActive = false;
                FootstepsChanged?.Invoke(false, Array.Empty<uint>());
            }
            activeFootstepSelector = null;
            useSpotBgm = false;
            LastSpotBgmResolution = null;
        }

        public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> arguments)
        {
            RequireInitialized();
            if (bus == ScenarioAudioBus.SoundEffect || bus == ScenarioAudioBus.Environment)
            {
                SetNativeInstanceVolume(bus, arguments);
                return;
            }
            if (bus == ScenarioAudioBus.BackgroundMusic)
            {
                var command = LovePlusNativeAudioVolumeCommand.Environment(arguments);
                backgroundMusic.SetVolume(command.Volume, unchecked((uint)command.Milliseconds));
            }
        }

        public void StartFootsteps(IReadOnlyList<uint> arguments)
        {
            RequireInitialized();
            var option = arguments != null && arguments.Count > 0 ? arguments[arguments.Count - 1] : 0;
            var selector = FootstepSelectorForOption(option);
            if (selector == uint.MaxValue)
            {
                soundEffectPool.PlayFootsteps(option, SoundClockMilliseconds, null);
                footstepsActive = false; activeFootstepSelector = null;
                FootstepsChanged?.Invoke(false, arguments ?? Array.Empty<uint>());
                return;
            }
            PlayCore(ScenarioAudioBus.SoundEffect, selector, arguments, false, nativeFootstep: true);
        }

        public void StopFootsteps(IReadOnlyList<uint> arguments)
        {
            RequireInitialized();
            soundEffectPool.StopFootsteps(arguments != null && arguments.Count > 0 ? arguments[arguments.Count - 1] : 0);
            footstepsActive = false; activeFootstepSelector = null;
            FootstepsChanged?.Invoke(false, arguments ?? Array.Empty<uint>());
        }

        public static uint FootstepSelectorForOption(uint option) => LovePlusNativeSoundEffectPool.FootstepSelector(option);

        public void SetGirlBgm(IReadOnlyList<uint> arguments)
        {
            if (arguments == null || arguments.Count == 0)
            {
                return;
            }
            var girlAxis = arguments[arguments.Count - 1];
            if (girlAxis >= 3)
            {
                PlaybackUnavailable?.Invoke(
                    ScenarioAudioBus.BackgroundMusic,
                    girlAxis,
                    "sdBgmGirl_girl_selector_outside_0_to_2");
                return;
            }
            girlBgmArguments = arguments.ToArray();
            useSpotBgm = false;
            activeGirlAxis = girlAxis;
            var relationship = girlBgmRelationshipProvider?.Invoke(girlAxis);
            if (!document.TryResolveGirlBgm(
                    girlAxis,
                    relationship,
                    relationship.HasValue,
                    out var entry))
            {
                PlaybackUnavailable?.Invoke(
                    ScenarioAudioBus.BackgroundMusic,
                    girlAxis,
                    "sdBgmGirl_verified_table_resolution_failed");
                return;
            }
            SetResolvedGirlBgm(arguments, entry.selector);
        }

        public void SetResolvedGirlBgm(IReadOnlyList<uint> arguments, uint selector)
        {
            girlBgmArguments = arguments.ToArray();
            activeGirlAxis = arguments[arguments.Count - 1];
            useSpotBgm = false;
            //268b88 supplies its own zero fade, independent of the script stack.
            Play(ScenarioAudioBus.BackgroundMusic, selector, Array.Empty<uint>());
        }

        public void ConfigureGirlBgmContext(
            uint girlAxis,
            int? relationshipState,
            bool useRelationshipState)
        {
            RequireInitialized();
            if (girlAxis >= 3)
            {
                throw new ArgumentOutOfRangeException(nameof(girlAxis));
            }
            if (relationshipState.HasValue &&
                (relationshipState.Value < 0 || relationshipState.Value > 3))
            {
                throw new ArgumentOutOfRangeException(nameof(relationshipState));
            }
            activeGirlAxis = girlAxis;
            ConfigureGirlBgmRelationshipProvider(girl => useRelationshipState && girl == girlAxis
                ? relationshipState : null);
        }

        public void ConfigureGirlBgmRelationshipProvider(Func<uint, int?> provider) =>
            girlBgmRelationshipProvider = provider ?? throw new ArgumentNullException(nameof(provider));

        public void ConfigureSpotBgmContextProvider(
            Func<LovePlusSpotBgmContext> contextProvider)
        {
            spotBgmContextProvider = contextProvider ??
                throw new ArgumentNullException(nameof(contextProvider));
        }

        public bool TryResolveConfiguredSpotBgm(
            out LovePlusSpotBgmResolution resolution,
            out string reason)
        {
            RequireInitialized();
            resolution = null;
            reason = null;
            if (spotBgmContextProvider == null)
            {
                reason = "sdBgmSpot_original_host_context_not_configured";
                return false;
            }

            LovePlusSpotBgmContext context;
            try
            {
                context = spotBgmContextProvider();
            }
            catch (Exception exception) when (
                exception is ArgumentException ||
                exception is InvalidOperationException ||
                exception is OverflowException)
            {
                reason = "sdBgmSpot_original_host_context_unavailable: " +
                    exception.Message;
                return false;
            }
            if (context == null || !document.TryResolveSpotBgm(context, out resolution))
            {
                reason = context == null
                    ? "sdBgmSpot_original_host_context_unavailable"
                    : $"sdBgmSpot_no_row_for_background_{context.RawSpotId}";
                resolution = null;
                return false;
            }
            return true;
        }

        public void SetSpotBgm()
        {
            useSpotBgm = true;
            if (!TryResolveConfiguredSpotBgm(out var resolution, out var reason))
            {
                PlaybackUnavailable?.Invoke(
                    ScenarioAudioBus.BackgroundMusic,
                    0u,
                    reason);
                return;
            }

            SetResolvedSpotBgm(resolution);
        }

        public void SetResolvedSpotBgm(LovePlusSpotBgmResolution resolution, bool backgroundMusicApplied = false)
        {
            if (resolution == null) throw new ArgumentNullException(nameof(resolution));
            useSpotBgm = true;
            LastSpotBgmResolution = resolution;
            LovePlusAudioProcessCommands.ApplySpotResolution(this, resolution, backgroundMusicApplied);

            Debug.Log(
                "LOVEPLUS_ORIGINAL_SPOT_AUDIO: " +
                $"raw={resolution.RawSpotId}, spot={resolution.ResolverSpotId}, " +
                $"bgm={(resolution.BgmSelector.HasValue ? $"0x{resolution.BgmSelector.Value:x8}" : "stop")}, " +
                $"ambience={(resolution.AmbienceSelector.HasValue ? $"0x{resolution.AmbienceSelector.Value:x8}" : "stop")}, " +
                $"schedule={resolution.SpotScheduleState?.ToString() ?? "none"}");
        }

        public void SetLipSync(bool enabled) => LipSyncChanged?.Invoke(enabled);

        public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind)
        {
            RequireInitialized();
            var voice = UnityScenarioVoicePlayback.Find(voiceSource);
            if (kind == ScenarioAudioWaitKind.Voice && voice != null) return voice.CreateWaitTicket();
            var ticket = new ScenarioAsyncTicket(
                ScenarioTicketKind.Audio, (uint)kind, $"audio:{kind}");
            waits.Add(ticket.Id, new WaitRecord { Kind = kind });
            return ticket;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            var voice = UnityScenarioVoicePlayback.Find(voiceSource);
            if (voice != null && voice.OwnsTicket(ticket)) return voice.IsComplete(ticket);
            if (ticket == null || ticket.Kind != ScenarioTicketKind.Audio ||
                !waits.TryGetValue(ticket.Id, out var wait))
            {
                return false;
            }
            var complete = wait.Kind == ScenarioAudioWaitKind.Voice
                ? voiceSource == null || !voiceSource.isPlaying
                : !soundEffectPool.IsBusy;
            if (complete)
            {
                waits.Remove(ticket.Id);
            }
            return complete;
        }

        private static void BuildSoundFontBindingIndex(
            LovePlusRandomSoundFontData soundfont,
            out Dictionary<(int, int, int), LovePlusRandomSampleBindingData> bindings,
            out HashSet<int> validPrograms)
        {
            bindings = soundfont.bindings.ToDictionary(
                binding => (binding.encoded_program, binding.key, binding.velocity));
            validPrograms = new HashSet<int>(
                soundfont.bindings.Select(binding => binding.encoded_program));
        }

        private static RandomContractLoadResult ParseRandomContractText(string contractText)
        {
            try
            {
                return new RandomContractLoadResult
                {
                    Document = LovePlusRandomAudioRuntimeDocument.FromJson(contractText),
                };
            }
            catch (Exception exception)
            {
                return new RandomContractLoadResult
                {
                    FailureKind = RandomContractFailureKind.InvalidContract,
                    ErrorDetail = exception.Message,
                };
            }
        }

        private IEnumerator LoadRandomContractViaWebRequestCoroutine(
            int generation,
            string contractUri,
            System.Threading.Tasks.TaskCompletionSource<RandomContractLoadResult> completion)
        {
            string contractText = null;
            using (var request = UnityWebRequest.Get(contractUri))
            {
                yield return request.SendWebRequest();
                if (this == null || generation != audioGeneration)
                {
                    completion.TrySetResult(new RandomContractLoadResult());
                    yield break;
                }
                if (request.result != UnityWebRequest.Result.Success)
                {
                    completion.TrySetResult(new RandomContractLoadResult
                    {
                        FailureKind = RandomContractFailureKind.LoadFailed,
                        ErrorDetail = request.error,
                    });
                    yield break;
                }
                contractText = request.downloadHandler.text;
            }

            var parseTask = System.Threading.Tasks.Task.Run(() => ParseRandomContractText(contractText));
            while (!parseTask.IsCompleted)
                yield return null;
            if (parseTask.IsFaulted)
            {
                completion.TrySetResult(new RandomContractLoadResult
                {
                    FailureKind = RandomContractFailureKind.InvalidContract,
                    ErrorDetail = parseTask.Exception?.GetBaseException().Message,
                });
                yield break;
            }
            completion.TrySetResult(parseTask.Result);
        }

        private System.Threading.Tasks.Task<RandomContractLoadResult> GetOrStartRandomContractTask(int generation)
        {
            if (randomRuntimeDocumentTask != null && randomRuntimeDocumentTaskGeneration == generation)
                return randomRuntimeDocumentTask;

            var contractUri = ResolveRandomRuntimeUri(
                "resource/audio/random_audio_runtime_contract_v1.json",
                "random_source/random_audio_runtime_contract_v1.json");
            randomRuntimeDocumentTaskGeneration = generation;
            if (TryGetLocalFilePath(contractUri, out var contractPath))
            {
                randomRuntimeDocumentTask = System.Threading.Tasks.Task.Run(() =>
                {
                    string contractText;
                    try
                    {
                        contractText = File.ReadAllText(contractPath, System.Text.Encoding.UTF8);
                    }
                    catch (Exception exception)
                    {
                        return new RandomContractLoadResult
                        {
                            FailureKind = RandomContractFailureKind.LoadFailed,
                            ErrorDetail = exception.GetBaseException().Message,
                        };
                    }
                    return ParseRandomContractText(contractText);
                });
                return randomRuntimeDocumentTask;
            }

            var completion = new System.Threading.Tasks.TaskCompletionSource<RandomContractLoadResult>(
                System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            randomRuntimeDocumentTask = completion.Task;
            StartCoroutine(LoadRandomContractViaWebRequestCoroutine(generation, contractUri, completion));
            return randomRuntimeDocumentTask;
        }

        private IEnumerator LoadAndSchedulePortableRandomSamples(
            PlaybackGroup group,
            LovePlusAudioEntryData entry)
        {
            var activeGeneration = audioGeneration;
            bool IsPlaybackAborted() => this == null || activeGeneration != audioGeneration || group.Stopped;

            if (randomRuntimeDocument == null)
            {
                var contractTask = GetOrStartRandomContractTask(activeGeneration);
                while (!contractTask.IsCompleted)
                {
                    if (IsPlaybackAborted())
                    {
                        group.PendingLoads = 0;
                        yield break;
                    }
                    yield return null;
                }

                if (this == null)
                {
                    group.PendingLoads = 0;
                    yield break;
                }

                RandomContractLoadResult contractResult;
                if (contractTask.IsFaulted)
                {
                    contractResult = new RandomContractLoadResult
                    {
                        FailureKind = RandomContractFailureKind.LoadFailed,
                        ErrorDetail = contractTask.Exception?.GetBaseException().Message,
                    };
                }
                else
                {
                    contractResult = contractTask.Result ?? new RandomContractLoadResult
                    {
                        FailureKind = RandomContractFailureKind.LoadFailed,
                        ErrorDetail = "empty_contract_result",
                    };
                }

                if (activeGeneration == audioGeneration)
                {
                    if (contractResult.Document != null)
                    {
                        randomRuntimeDocument ??= contractResult.Document;
                    }
                    else if (ReferenceEquals(randomRuntimeDocumentTask, contractTask))
                    {
                        randomRuntimeDocumentTask = null;
                    }
                }

                if (IsPlaybackAborted())
                {
                    group.PendingLoads = 0;
                    yield break;
                }

                if (contractResult.FailureKind == RandomContractFailureKind.LoadFailed)
                {
                    FailPortableRandom(group, $"runtime_contract_load_failed:{contractResult.ErrorDetail}");
                    yield break;
                }
                if (contractResult.FailureKind == RandomContractFailureKind.InvalidContract ||
                    randomRuntimeDocument == null)
                {
                    FailPortableRandom(group, $"runtime_contract_invalid:{contractResult.ErrorDetail}");
                    yield break;
                }
            }
            if (IsPlaybackAborted())
            {
                group.PendingLoads = 0;
                yield break;
            }
            if (!randomRuntimeDocument.TryGet(
                    entry.selector, out var row, out var sequence, out var soundfont))
            {
                FailPortableRandom(group, "runtime_recipe_missing");
                yield break;
            }

            var soundfontCacheKey = $"{soundfont.source}:{soundfont.runtime_path}:{soundfont.sha256}:{soundfont.sample_pcm_sha256}";
            byte[] soundfontBytes = null;
            if (!cachedSoundFonts.TryGetValue(soundfontCacheKey, out var cachedSoundFont) || cachedSoundFont?.Pcm == null)
            {
                var soundfontUri = ResolveRandomRuntimeUri(soundfont.source, soundfont.runtime_path);
                if (TryGetLocalFilePath(soundfontUri, out var soundfontPath))
                {
                    var readTask = System.Threading.Tasks.Task.Run(() => File.ReadAllBytes(soundfontPath));
                    while (!readTask.IsCompleted)
                    {
                        if (IsPlaybackAborted())
                        {
                            group.PendingLoads = 0;
                            yield break;
                        }
                        yield return null;
                    }
                    if (IsPlaybackAborted())
                    {
                        group.PendingLoads = 0;
                        yield break;
                    }
                    if (readTask.IsFaulted)
                    {
                        FailPortableRandom(
                            group,
                            $"soundfont_load_failed:{soundfont.runtime_path}:{readTask.Exception?.GetBaseException().Message}");
                        yield break;
                    }
                    soundfontBytes = readTask.Result;
                }
                else
                {
                    using (var request = UnityWebRequest.Get(soundfontUri))
                    {
                        yield return request.SendWebRequest();
                        if (IsPlaybackAborted())
                        {
                            group.PendingLoads = 0;
                            yield break;
                        }
                        if (request.result != UnityWebRequest.Result.Success)
                        {
                            FailPortableRandom(
                                group, $"soundfont_load_failed:{soundfont.runtime_path}:{request.error}");
                            yield break;
                        }
                        soundfontBytes = request.downloadHandler.data;
                    }
                }
            }
            {
                if (IsPlaybackAborted())
                {
                    group.PendingLoads = 0;
                    yield break;
                }
                try
                {
                    if (!cachedSoundFonts.TryGetValue(soundfontCacheKey, out cachedSoundFont) || cachedSoundFont?.Pcm == null)
                    {
                        var builtPcm = new LovePlusSoundFontPcm(soundfont, soundfontBytes);
                        BuildSoundFontBindingIndex(soundfont, out var builtBindings, out var builtPrograms);
                        cachedSoundFont = new CachedSoundFont
                        {
                            Pcm = builtPcm,
                            BindingSource = soundfont,
                            Bindings = builtBindings,
                            ValidPrograms = builtPrograms,
                        };
                        cachedSoundFonts[soundfontCacheKey] = cachedSoundFont;
                    }
                    else if (!ReferenceEquals(cachedSoundFont.BindingSource, soundfont) ||
                             cachedSoundFont.Bindings == null ||
                             cachedSoundFont.ValidPrograms == null)
                    {
                        BuildSoundFontBindingIndex(soundfont, out var refreshedBindings, out var refreshedPrograms);
                        cachedSoundFont.Bindings = refreshedBindings;
                        cachedSoundFont.ValidPrograms = refreshedPrograms;
                        cachedSoundFont.BindingSource = soundfont;
                    }

                    var pcm = cachedSoundFont.Pcm;
                    var noteBindings = cachedSoundFont.Bindings;
                    var validPrograms = cachedSoundFont.ValidPrograms;
                    var seed = ((ulong)entry.selector << 32) |
                        unchecked(++portableRandomPlaybackCounter);
                    LovePlusBcseqNaturalNoteWait ResolveNaturalNoteWait(
                        int program, int key, int velocity)
                    {
                        if (!noteBindings.TryGetValue(
                                (program, key, velocity), out var binding))
                        {
                            throw new FormatException(
                                $"No SoundFont natural-note zone for " +
                                $"{program}/{key}/{velocity}.");
                        }
                        return new LovePlusBcseqNaturalNoteWait
                        {
                            DurationSeconds = binding.samples.Max(
                                sample => sample.duration_seconds),
                            Loops = binding.samples.Any(sample => sample.loops),
                        };
                    }
                    var execution = LovePlusBcseqInterpreter.Execute(
                        sequence,
                        row.bcseq_entry_offset,
                        seed,
                        bcseqGlobalState,
                        ResolveNaturalNoteWait,
                        row.initial_soundfont_encoded_program);
                    group.PendingLoads = 0;
                    var startDsp = AudioSettings.dspTime + (group.FrameSynchronized ? 0.0 : ChainedScheduleLookaheadSeconds);
                    BeginNativeStartEnvelope(group, startDsp);
                    var playback = new PortablePlaybackState
                    {
                        StartDsp = startDsp,
                        MaximumEndDsp = startDsp,
                    };
                    SchedulePortableRandomExecutionBatch(
                        group, row, pcm, noteBindings, validPrograms, execution, playback);
                    if (execution.Continuation != null)
                    {
                        group.HasLoop = true;
                        StartCoroutine(ContinuePortableRandomExecution(
                            group,
                            row,
                            sequence,
                            pcm,
                            noteBindings,
                            validPrograms,
                            seed,
                            ResolveNaturalNoteWait,
                            playback,
                            execution.Continuation));
                    }
                    group.ScheduledEndDsp = group.HasLoop
                        ? double.PositiveInfinity
                        : playback.MaximumEndDsp;
                    PlaybackStarted?.Invoke(group.Bus, entry);
                }
                catch (Exception exception)
                {
                    FailPortableRandom(group, $"sample_scheduler_failed:{exception.Message}");
                    yield break;
                }
            }
        }

        private void SchedulePortableRandomExecutionBatch(
            PlaybackGroup group,
            LovePlusRandomAudioRuntimeRow row,
            LovePlusSoundFontPcm pcm,
            Dictionary<(int, int, int), LovePlusRandomSampleBindingData> bindings,
            HashSet<int> validPrograms,
            LovePlusBcseqExecution execution,
            PortablePlaybackState playback)
        {
            var indexedEvents = execution.Events.Select(
                (value, index) => (value, index)).ToArray();
            playback.TicksPerQuarterNote = execution.TicksPerQuarterNote;
            var tempoEvents = execution.Events.Where(value =>
                value.Kind == "tempo_bpm" && value.Track == 0).ToArray();
            if (tempoEvents.Length == 0)
            {
                tempoEvents = execution.Events.Where(value =>
                    value.Kind == "tempo_bpm").ToArray();
            }
            foreach (var tempo in tempoEvents)
            {
                playback.TempoByTick[tempo.Tick] = tempo.Values[0];
            }
            var maximumEnd = playback.MaximumEndDsp;
            foreach (var track in execution.Tracks.OrderBy(value => value.Track))
            {
                if (!playback.Tracks.TryGetValue(track.Track, out var state))
                {
                    state = new PortableTrackState
                    {
                        Program = row.initial_soundfont_encoded_program,
                    };
                    playback.Tracks.Add(track.Track, state);
                }
                foreach (var indexed in indexedEvents.Where(value =>
                    value.value.Track == track.Track).OrderBy(value => value.value.Tick)
                    .ThenBy(value => value.index))
                {
                    var audioEvent = indexed.value;
                    switch (audioEvent.Kind)
                    {
                        case "program":
                            if (validPrograms.Contains(audioEvent.Values[0]))
                            {
                                state.Program = audioEvent.Values[0];
                            }
                            break;
                        case "volume": state.Volume = audioEvent.Values[0]; break;
                        case "expression": state.Expression = audioEvent.Values[0]; break;
                        case "pan": state.Pan = audioEvent.Values[0]; break;
                        case "transpose": state.Transpose = audioEvent.Values[0]; break;
                        case "pitch_bend":
                            state.PitchBend = audioEvent.Values[0];
                            RecordTrackPitchAutomation(playback, state, audioEvent.Tick);
                            break;
                        case "pitch_bend_range":
                            state.PitchBendRange = audioEvent.Values[0];
                            RecordTrackPitchAutomation(playback, state, audioEvent.Tick);
                            break;
                        case "attack": state.AttackOverride = Mathf.Clamp(audioEvent.Values[0], 0, 127); break;
                        case "decay": state.DecayOverride = Mathf.Clamp(audioEvent.Values[0], 0, 127); break;
                        case "sustain": state.SustainOverride = Mathf.Clamp(audioEvent.Values[0], 0, 127); break;
                        case "release": state.ReleaseOverride = Mathf.Clamp(audioEvent.Values[0], 0, 127); break;
                        case "modulation":
                        case "vibrato_depth":
                            state.VibratoDepth = Mathf.Clamp(audioEvent.Values[0], 0, 127);
                            break;
                        case "vibrato_rate":
                            state.VibratoRate = Mathf.Clamp(audioEvent.Values[0], 0, 127);
                            break;
                        case "vibrato_delay":
                            state.VibratoDelayTicks = Mathf.Max(0, audioEvent.Values[0]);
                            break;
                        case "sweep_pitch":
                            state.SweepPitch = audioEvent.Values[0];
                            break;
                        case "master_volume":
                            playback.MasterVolume = audioEvent.Values[0];
                            break;
                        case "note":
                            var bindingKey = (
                                state.Program, audioEvent.Values[0], audioEvent.Values[1]);
                            if (!bindings.TryGetValue(bindingKey, out var binding))
                            {
                                throw new FormatException(
                                    $"No SoundFont zone for program/key/velocity {bindingKey}.");
                            }
                            var noteStart = playback.StartDsp +
                                PortableSecondsAtTick(playback, audioEvent.Tick);
                            var noteEnd = audioEvent.Values[2] > 0
                                ? noteStart + PortableSecondsAtTick(
                                    playback,
                                    audioEvent.Tick + audioEvent.Values[2]) -
                                    PortableSecondsAtTick(playback, audioEvent.Tick)
                                : double.PositiveInfinity;
                            foreach (var sample in binding.samples)
                            {
                                SchedulePortableSample(
                                    group, pcm, sample, state, playback.MasterVolume,
                                    audioEvent.Values[1], noteStart, noteEnd,
                                    ref maximumEnd);
                            }
                            break;
                    }
                }
            }
            playback.MaximumEndDsp = maximumEnd;
        }

        private static double PortableSecondsAtTick(
            PortablePlaybackState playback,
            int targetTick)
        {
            var elapsed = 0.0;
            var previousTick = 0;
            var bpm = 120;
            foreach (var tempo in playback.TempoByTick)
            {
                if (tempo.Key > targetTick)
                {
                    break;
                }
                elapsed += (tempo.Key - previousTick) * 60.0 /
                    bpm / playback.TicksPerQuarterNote;
                previousTick = tempo.Key;
                bpm = tempo.Value;
            }
            return elapsed + (targetTick - previousTick) * 60.0 /
                bpm / playback.TicksPerQuarterNote;
        }

        private IEnumerator ContinuePortableRandomExecution(
            PlaybackGroup group,
            LovePlusRandomAudioRuntimeRow row,
            LovePlusRandomSequenceData sequence,
            LovePlusSoundFontPcm pcm,
            Dictionary<(int, int, int), LovePlusRandomSampleBindingData> noteBindings,
            HashSet<int> validPrograms,
            ulong seed,
            Func<int, int, int, LovePlusBcseqNaturalNoteWait> naturalNoteWait,
            PortablePlaybackState playback,
            LovePlusBcseqContinuation continuation)
        {
            var activeGeneration = audioGeneration;
            bool IsContinuationAborted() => this == null || activeGeneration != audioGeneration || group.Stopped;
            const double scheduleAheadSeconds = 0.15;
            var reportedFirstContinuation = false;
            while (!IsContinuationAborted() && continuation != null)
            {
                if (continuation.Tracks == null || continuation.Tracks.Length == 0)
                {
                    FailPortableRandom(group, "continuation_has_no_tracks");
                    yield break;
                }
                var earliestTick = continuation.Tracks.Min(track => track.Tick);
                var dueTracks = continuation.Tracks
                    .Where(track => track.Tick == earliestTick)
                    .Select(track => track.Track)
                    .ToArray();
                var boundaryDsp = playback.StartDsp +
                    PortableSecondsAtTick(playback, earliestTick);
                while (!IsContinuationAborted() &&
                       AudioSettings.dspTime < boundaryDsp - scheduleAheadSeconds)
                {
                    yield return null;
                }
                if (IsContinuationAborted())
                {
                    yield break;
                }
                try
                {
                    var execution = LovePlusBcseqInterpreter.Execute(
                        sequence,
                        row.bcseq_entry_offset,
                        seed,
                        bcseqGlobalState,
                        naturalNoteWait,
                        row.initial_soundfont_encoded_program,
                        1,
                        continuation,
                        dueTracks);
                    SchedulePortableRandomExecutionBatch(
                        group, row, pcm, noteBindings, validPrograms, execution, playback);
                    if (!reportedFirstContinuation)
                    {
                        reportedFirstContinuation = true;
                        Debug.Log(
                            $"LOVEPLUS_BCSEQ_LOOP_CONTINUATION: " +
                            $"selector=0x{group.Selector:x8}, " +
                            $"tracks={string.Join(",", dueTracks)}, tick={earliestTick}");
                    }
                    continuation = execution.Continuation;
                }
                catch (Exception exception)
                {
                    FailPortableRandom(
                        group, $"sample_continuation_failed:{exception.Message}");
                    yield break;
                }
                yield return null;
            }
        }

        private const int MaxActivePortableVoicesPerGroup = 24;

        private static void RecordTrackPitchAutomation(
            PortablePlaybackState playback,
            PortableTrackState state,
            int tick)
        {
            var eventDsp = playback.StartDsp + PortableSecondsAtTick(playback, tick);
            var bendSemitones = (float)(state.PitchBend / 128.0 * state.PitchBendRange);
            state.PitchAutomation.Add(new TrackPitchPoint
            {
                DspTime = eventDsp,
                BendSemitones = bendSemitones,
            });
            if (state.PitchAutomation.Count > 128)
                state.PitchAutomation.RemoveRange(0, state.PitchAutomation.Count - 128);
        }

        private static LovePlusSf2Articulation ResolveEffectiveArticulation(
            LovePlusSf2Articulation baseArt,
            PortableTrackState state,
            double secondsPerTick)
        {
            var attack = state.AttackOverride.HasValue
                ? CtrAttackByteToSeconds(state.AttackOverride.Value)
                : baseArt.AttackSeconds;
            var decay = state.DecayOverride.HasValue
                ? CtrDecayReleaseByteToSeconds(state.DecayOverride.Value)
                : baseArt.DecaySeconds;
            var sustain = state.SustainOverride.HasValue
                ? Mathf.Clamp01(state.SustainOverride.Value / 127f)
                : baseArt.SustainLevel;
            var release = state.ReleaseOverride.HasValue
                ? CtrDecayReleaseByteToSeconds(state.ReleaseOverride.Value)
                : baseArt.ReleaseSeconds;
            var vibDepth = state.VibratoDepth > 0
                ? (state.VibratoDepth / 127f) * 0.5f
                : baseArt.VibratoDepthSemitones;
            var vibRateHz = state.VibratoDepth > 0
                ? Mathf.Lerp(1.5f, 11f, state.VibratoRate / 127f)
                : baseArt.VibratoFrequencyHz;
            var vibDelay = state.VibratoDelayTicks > 0
                ? (float)(state.VibratoDelayTicks * secondsPerTick)
                : baseArt.VibratoDelaySeconds;
            return new LovePlusSf2Articulation(
                baseArt.DelaySeconds,
                attack,
                baseArt.HoldSeconds,
                decay,
                sustain,
                release,
                vibDelay,
                vibRateHz,
                vibDepth);
        }

        private static float CtrAttackByteToSeconds(int attackByte)
        {
            // Nintendo CTR CBNK/BCSEQ: 127 = instant attack (0s), lower values lengthen attack.
            if (attackByte >= 126) return 0f;
            var norm = 1f - Mathf.Clamp01(attackByte / 127f);
            return norm * norm * 1.8f;
        }

        private static float CtrDecayReleaseByteToSeconds(int rateByte)
        {
            // Nintendo CTR CBNK/BCSEQ: 127 = fastest release, lower values sustain longer.
            if (rateByte >= 127) return LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds;
            var norm = 1f - Mathf.Clamp01(rateByte / 127f);
            return Mathf.Max(LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds, norm * norm * 2.4f);
        }

        private void EnforcePortableVoicePolyphonyAndExclusiveClass(
            PlaybackGroup group,
            int exclusiveClass,
            double startDsp)
        {
            var now = AudioSettings.dspTime;
            if (exclusiveClass > 0)
            {
                for (var i = 0; i < group.PortableVoices.Count; i++)
                {
                    var v = group.PortableVoices[i];
                    if (v.ExclusiveClass == exclusiveClass && v.StartDsp <= startDsp && v.NoteOffDsp > startDsp)
                    {
                        v.NoteOffDsp = startDsp;
                        var fastStop = startDsp + LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds;
                        if (fastStop < v.ActualStopDsp)
                        {
                            v.ActualStopDsp = fastStop;
                            if (v.Source != null) v.Source.SetScheduledEndTime(fastStop);
                        }
                    }
                }
            }

            var activeCount = 0;
            PortableNoteVoice stealCandidate = null;
            for (var i = 0; i < group.PortableVoices.Count; i++)
            {
                var v = group.PortableVoices[i];
                if (v.Source == null || v.ActualStopDsp <= now) continue;
                activeCount++;
                if (stealCandidate == null || v.StartDsp < stealCandidate.StartDsp)
                    stealCandidate = v;
            }
            if (activeCount >= MaxActivePortableVoicesPerGroup && stealCandidate?.Source != null)
            {
                var stealOff = Math.Max(now, startDsp);
                stealCandidate.NoteOffDsp = Math.Min(stealCandidate.NoteOffDsp, stealOff);
                var fastStop = stealOff + LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds;
                if (fastStop < stealCandidate.ActualStopDsp)
                {
                    stealCandidate.ActualStopDsp = fastStop;
                    stealCandidate.Source.SetScheduledEndTime(fastStop);
                }
            }
        }

        private void RegisterPortableNoteVoice(
            PlaybackGroup group,
            AudioSource source,
            PortableTrackState state,
            int exclusiveClass,
            float baseGain,
            float basePitch,
            double startDsp,
            double noteOffDsp,
            double actualStopDsp,
            LovePlusSf2Articulation articulation)
        {
            var voice = new PortableNoteVoice
            {
                Source = source,
                Track = state,
                ExclusiveClass = exclusiveClass,
                BaseGain = baseGain,
                BasePitch = basePitch,
                StartDsp = startDsp,
                NoteOffDsp = noteOffDsp,
                ActualStopDsp = actualStopDsp,
                Articulation = articulation,
                SweepSemitones = Mathf.Clamp(state.SweepPitch / 64f, -12f, 12f),
            };
            group.PortableVoices.Add(voice);
            ApplyPortableVoiceInstant(group, voice, AudioSettings.dspTime);
        }

        private void UpdatePortableVoices(PlaybackGroup group, double now)
        {
            if (group.Stopped || group.PortableVoices.Count == 0) return;
            for (var i = group.PortableVoices.Count - 1; i >= 0; i--)
            {
                var voice = group.PortableVoices[i];
                if (voice.Source == null || now > voice.ActualStopDsp + 0.05)
                {
                    group.PortableVoices.RemoveAt(i);
                    continue;
                }
                ApplyPortableVoiceInstant(group, voice, now);
            }
        }

        private void ApplyPortableVoiceInstant(PlaybackGroup group, PortableNoteVoice voice, double now)
        {
            var src = voice.Source;
            if (src == null) return;
            var elapsed = Math.Max(0.0, now - voice.StartDsp);
            double? noteOffElapsed = !double.IsPositiveInfinity(voice.NoteOffDsp) && now >= voice.NoteOffDsp
                ? now - voice.NoteOffDsp
                : (double?)null;
            var env = voice.Articulation.EvaluateAmplitude(elapsed, noteOffElapsed);
            var effectiveGain = voice.BaseGain * env;
            group.SourceGains[src] = effectiveGain;
            src.volume = SourceVolume(group, src, now);

            var modSemitones = 0f;
            if (voice.Track != null && voice.Track.PitchAutomation.Count > 0 && now >= voice.StartDsp)
            {
                var initialBend = voice.Track.EvaluateBendSemitones(voice.StartDsp);
                var liveBend = voice.Track.EvaluateBendSemitones(now);
                modSemitones += liveBend - initialBend;
            }
            if (Mathf.Abs(voice.Articulation.VibratoDepthSemitones) > 0.001f &&
                elapsed > voice.Articulation.VibratoDelaySeconds)
            {
                var lfoTime = (float)(elapsed - voice.Articulation.VibratoDelaySeconds);
                var fadeIn = Mathf.Clamp01(lfoTime / 0.08f);
                modSemitones += voice.Articulation.VibratoDepthSemitones * fadeIn *
                    Mathf.Sin(2f * Mathf.PI * voice.Articulation.VibratoFrequencyHz * lfoTime);
            }
            if (Mathf.Abs(voice.SweepSemitones) > 0.001f && now >= voice.StartDsp)
            {
                var sweepProgress = Mathf.Clamp01((float)(elapsed / 0.25));
                modSemitones += voice.SweepSemitones * (1f - sweepProgress);
            }
            if (Mathf.Abs(modSemitones) > 0.0005f)
            {
                src.pitch = Mathf.Clamp(voice.BasePitch * Mathf.Pow(2f, modSemitones / 12f), 0.01f, 3f);
            }
        }

        private void SchedulePortableSample(
            PlaybackGroup group,
            LovePlusSoundFontPcm pcm,
            LovePlusRandomResolvedSampleData sample,
            PortableTrackState state,
            int masterVolume,
            int velocity,
            double startDsp,
            double noteEndDsp,
            ref double maximumEnd)
        {
            var bendSemitones = state.PitchBend / 128.0 * state.PitchBendRange;
            var pitch = (float)Math.Pow(2.0, (state.Transpose + bendSemitones) / 12.0);
            if (pitch < 0.01f || pitch > 3f)
            {
                throw new FormatException($"Portable AudioSource pitch {pitch} is outside range.");
            }
            var attenuation = Math.Pow(
                10.0, -Math.Max(0, sample.initial_attenuation_centibels) / 200.0);
            var gain = (float)(
                state.Volume / 127.0 * state.Expression / 127.0 *
                masterVolume / 127.0 * velocity / 127.0 * attenuation);
            var pan = Mathf.Clamp(
                (state.Pan - 64f) / 63f + sample.pan_units / 500f,
                -1f,
                1f);
            if ((sample.sample_type & 0x2) != 0)
            {
                pan = 1f;
            }
            else if ((sample.sample_type & 0x4) != 0)
            {
                pan = -1f;
            }

            var articulation = ResolveEffectiveArticulation(
                pcm.GetArticulation(sample), state, 60.0 / 120.0 / 48.0);
            var releaseTail = Mathf.Clamp(articulation.ReleaseSeconds,
                LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds, 1.5f);
            EnforcePortableVoicePolyphonyAndExclusiveClass(group, sample.exclusive_class, startDsp);

            if (!sample.loops)
            {
                var clip = pcm.GetFullClip(sample);
                var source = CreatePortableSource(group, clip, gain, pan, pitch, false);
                source.PlayScheduled(startDsp);
                var naturalEnd = startDsp + clip.length / pitch;
                var actualStop = naturalEnd;
                if (!double.IsPositiveInfinity(noteEndDsp) && noteEndDsp < naturalEnd)
                {
                    actualStop = Math.Min(naturalEnd, noteEndDsp + releaseTail);
                    source.SetScheduledEndTime(actualStop);
                }
                RegisterPortableNoteVoice(
                    group, source, state, sample.exclusive_class, gain, pitch,
                    startDsp, Math.Min(noteEndDsp, naturalEnd), actualStop, articulation);
                maximumEnd = Math.Max(maximumEnd, actualStop);
                StartCoroutine(ReleasePortableSourceAfterDsp(
                    group, source, actualStop));
                return;
            }

            var intro = pcm.GetIntroClip(sample);
            var loopStart = startDsp;
            if (intro != null)
            {
                var introSource = CreatePortableSource(
                    group, intro, gain, pan, pitch, false);
                introSource.PlayScheduled(startDsp);
                loopStart += intro.length / pitch;
                if (!double.IsPositiveInfinity(noteEndDsp) && noteEndDsp < loopStart)
                {
                    var introStop = Math.Min(loopStart, noteEndDsp + releaseTail);
                    introSource.SetScheduledEndTime(introStop);
                    RegisterPortableNoteVoice(
                        group, introSource, state, sample.exclusive_class, gain, pitch,
                        startDsp, noteEndDsp, introStop, articulation);
                    if (noteEndDsp + releaseTail <= loopStart)
                    {
                        maximumEnd = Math.Max(maximumEnd, introStop);
                        StartCoroutine(ReleasePortableSourceAfterDsp(
                            group, introSource, introStop));
                        return;
                    }
                }
                else
                {
                    RegisterPortableNoteVoice(
                        group, introSource, state, sample.exclusive_class, gain, pitch,
                        startDsp, double.PositiveInfinity, loopStart, articulation);
                }
                StartCoroutine(ReleasePortableSourceAfterDsp(
                    group, introSource, loopStart));
            }
            var loopClip = pcm.GetLoopClip(sample);
            var loopSource = CreatePortableSource(
                group, loopClip, gain, pan, pitch, true);
            loopSource.PlayScheduled(loopStart);
            if (double.IsPositiveInfinity(noteEndDsp))
            {
                RegisterPortableNoteVoice(
                    group, loopSource, state, sample.exclusive_class, gain, pitch,
                    startDsp, double.PositiveInfinity, double.PositiveInfinity, articulation);
                group.HasLoop = true;
            }
            else
            {
                var loopStop = Math.Max(loopStart, noteEndDsp + releaseTail);
                loopSource.SetScheduledEndTime(loopStop);
                RegisterPortableNoteVoice(
                    group, loopSource, state, sample.exclusive_class, gain, pitch,
                    startDsp, noteEndDsp, loopStop, articulation);
                maximumEnd = Math.Max(maximumEnd, loopStop);
                StartCoroutine(ReleasePortableSourceAfterDsp(
                    group, loopSource, loopStop));
            }
        }

        private IEnumerator ReleasePortableSourceAfterDsp(
            PlaybackGroup group,
            AudioSource source,
            double releaseDsp)
        {
            while (!group.Stopped && source != null &&
                   AudioSettings.dspTime < releaseDsp + 0.02)
            {
                yield return null;
            }
            if (group.Stopped || source == null)
            {
                yield break;
            }
            group.Sources.Remove(source);
            group.SourceGains.Remove(source);
            group.ReleaseGains.Remove(source);
            DestroyOutputSource(source);
        }

        private AudioSource CreatePortableSource(
            PlaybackGroup group,
            AudioClip clip,
            float gain,
            float pan,
            float pitch,
            bool loop)
        {
            var source = CreateSource(group, clip, loop);
            source.volume = userBusVolumes[group.Bus] *
                group.ArchiveGain * gain * CurrentNativeVolume(group, AudioSettings.dspTime) *
                CurrentStartEnvelope(group, AudioSettings.dspTime);
            source.panStereo = pan;
            source.pitch = pitch;
            group.Sources.Add(source);
            group.SourceGains[source] = gain;
            return source;
        }

        private void FailPortableRandom(PlaybackGroup group, string reason)
        {
            group.PendingLoads = 0;
            group.Stopped = true;
            PlaybackUnavailable?.Invoke(group.Bus, group.Selector, reason);
        }

        private IEnumerator LoadAndSchedule(
            PlaybackGroup group,
            LovePlusAudioEntryData entry,
            LovePlusAudioLayerData[] playbackLayers)
        {
            var cacheForUi = group.TransientUiEffect || IsCacheableUiEffect(entry);
            var prebakeBgm = Application.isMobilePlatform && !Application.isEditor &&
                group.Bus == ScenarioAudioBus.BackgroundMusic;
            var loaded = new List<(LovePlusAudioLayerData layer, LovePlusAudioAssetData asset, AudioClip clip, bool prebaked, bool runtimeCreated)>();
            foreach (var layer in playbackLayers)
            {
                var layerHasIntro = layer.assets.Any(a => a.role == "intro");
                foreach (var asset in layer.assets)
                {
                    if (cacheForUi && cachedUiClips.TryGetValue(asset.path, out var existingClip) && existingClip != null)
                    {
                        group.PendingLoads--;
                        loaded.Add((layer, asset, existingClip, false, true));
                        continue;
                    }
                    if (!cacheForUi && TryAcquireCachedBgmClip(group, asset.path, prebakeBgm, out var cachedBgmClip, out var cachedPrebaked))
                    {
                        group.PendingLoads--;
                        loaded.Add((layer, asset, cachedBgmClip, cachedPrebaked, true));
                        continue;
                    }
                    AudioClip clip = null;
                    var decodedLocally = false;
                    var prebakedClip = false;
                    if (TryResolveLocalPortableVorbisPath(asset.path, out var localVorbisPath))
                    {
                        var decodeTask = System.Threading.Tasks.Task.Run(() =>
                        {
                            var pcm = LovePlusVorbisDecoder.DecodeToNativePcm(File.ReadAllBytes(localVorbisPath));
                            try
                            {
                                if (prebakeBgm)
                                    LovePlusBgmOutputGain.ProcessNativeSamplesInPlace(pcm.Buffer, pcm.SampleCount);
                                return pcm;
                            }
                            catch
                            {
                                pcm.Dispose();
                                throw;
                            }
                        });
                        while (!decodeTask.IsCompleted) yield return null;
                        if (group.Stopped)
                        {
                            if (decodeTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
                                decodeTask.Result?.Dispose();
                            yield break;
                        }
                        if (!decodeTask.IsFaulted)
                        {
                            group.PendingLoads--;
                            using (var nativePcm = decodeTask.Result)
                            {
                                clip = LovePlusVorbisDecoder.CreateClip(
                                    Path.GetFileNameWithoutExtension(localVorbisPath), nativePcm);
                            }
                            decodedLocally = true;
                            prebakedClip = prebakeBgm;
                        }
                        else if (!(decodeTask.Exception?.GetBaseException() is DllNotFoundException))
                        {
                            group.PendingLoads--;
                            group.Stopped = true;
                            PlaybackUnavailable?.Invoke(
                                group.Bus, group.Selector,
                                $"asset_decode_failed:{asset.path}:{decodeTask.Exception?.GetBaseException().Message}");
                            yield break;
                        }
                    }
                    if (!decodedLocally)
                    {
                        var uri = ResolveAssetUri(asset.path);
                        using (var request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS))
                        {
                            // Stream standalone loop-only BGM/ambient clips to avoid full PCM decode spikes;
                            // keep full decode when sample-accurate intro->loop handoff or UI caching is needed.
                            var canStream = !cacheForUi && !layerHasIntro && asset.role == "loop";
                            ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = canStream;
                            yield return request.SendWebRequest();
                            if (RetireCancelledDecode(group, request)) yield break;
                            group.PendingLoads--;
                            if (request.result != UnityWebRequest.Result.Success)
                            {
                                group.Stopped = true;
                                PlaybackUnavailable?.Invoke(
                                    group.Bus, group.Selector,
                                    $"asset_load_failed:{asset.path}:{request.error}");
                                yield break;
                            }
                            clip = DownloadHandlerAudioClip.GetContent(request);
                        }
                    }
                    if (clip == null)
                    {
                        group.Stopped = true;
                        PlaybackUnavailable?.Invoke(
                            group.Bus, group.Selector, $"asset_decode_failed:{asset.path}");
                        yield break;
                    }
                    loaded.Add((layer, asset, clip, prebakedClip, decodedLocally));
                    if (cacheForUi && !cachedUiClips.ContainsKey(asset.path))
                        cachedUiClips[asset.path] = clip;
                    else if (!cacheForUi && group.Bus == ScenarioAudioBus.BackgroundMusic && decodedLocally)
                        RegisterLoadedBgmClip(group, asset.path, clip, prebakedClip);
                    else
                        group.Clips.Add(clip);
                    if (group.Stopped)
                    {
                        yield break;
                    }
                }
            }

            var requiresChainedDsp = playbackLayers.Length > 1 ||
                loaded.Any(value => value.asset.role == "loop" || value.asset.role == "intro");
            var startDsp = AudioSettings.dspTime +
                (group.FrameSynchronized || !requiresChainedDsp ? 0.0 : ChainedScheduleLookaheadSeconds);
            BeginNativeStartEnvelope(group, startDsp);
            var maximumEnd = startDsp;
            foreach (var layer in playbackLayers)
            {
                var layerAssets = loaded.Where(value => ReferenceEquals(value.layer, layer)).ToArray();
                var oneShot = layerAssets.FirstOrDefault(value => value.asset.role == "one_shot");
                if (oneShot.clip != null)
                {
                    var source = CreateSource(group, oneShot.clip, false, oneShot.prebaked);
                    group.Sources.Add(source);
                    if (!requiresChainedDsp)
                        source.Play();
                    else
                        source.PlayScheduled(startDsp);
                    maximumEnd = Math.Max(maximumEnd, startDsp + oneShot.clip.length);
                    continue;
                }

                var intro = layerAssets.FirstOrDefault(value => value.asset.role == "intro");
                var loop = layerAssets.FirstOrDefault(value => value.asset.role == "loop");
                if (loop.clip == null)
                {
                    group.Stopped = true;
                    PlaybackUnavailable?.Invoke(
                        group.Bus, group.Selector, $"layer_{layer.layer_index}_has_no_loop_asset");
                    yield break;
                }
                var loopStart = startDsp;
                AudioSource introSource = null;
                if (intro.clip != null)
                {
                    introSource = CreateSource(group, intro.clip, false, intro.prebaked);
                    group.Sources.Add(introSource);
                    introSource.PlayScheduled(startDsp);
                    loopStart += intro.clip.length;
                }
                var loopSource = CreateSource(group, loop.clip, true, loop.prebaked);
                group.Sources.Add(loopSource);
                loopSource.PlayScheduled(loopStart);
                RecordIntroLoopSegment(
                    group,
                    introSource,
                    loopSource,
                    startDsp,
                    intro.asset?.path,
                    loop.asset?.path,
                    intro.prebaked,
                    loop.prebaked,
                    intro.runtimeCreated || loop.runtimeCreated);
                group.HasLoop = true;
            }
            group.ScheduledEndDsp = group.HasLoop ? double.PositiveInfinity : maximumEnd;
            PlaybackStarted?.Invoke(group.Bus, entry);
        }

        private IEnumerator LoadAndScheduleBoundedRandom(
            PlaybackGroup group,
            LovePlusAudioEntryData entry)
        {
            var selected = entry.variants[
                UnityEngine.Random.Range(0, entry.variants.Length)];
            var requiresAllVariants = entry.variants.Any(variant =>
                variant.layers.Any(layer => entry.CanResampleControlFlowLayer(layer.layer_index)));
            var variantsToLoad = requiresAllVariants ? entry.variants : new[] { selected };
            if (!requiresAllVariants)
            {
                group.PendingLoads = selected.layers.Sum(layer => layer.assets.Length);
            }
            var prebakeBgm = Application.isMobilePlatform && !Application.isEditor &&
                group.Bus == ScenarioAudioBus.BackgroundMusic;
            var loaded = new List<LoadedRandomAsset>();
            foreach (var variant in variantsToLoad)
            {
                foreach (var layer in variant.layers)
                {
                    foreach (var asset in layer.assets)
                    {
                        if (TryAcquireCachedBgmClip(group, asset.path, prebakeBgm, out var cachedRandomBgm, out var cachedRandomPrebaked))
                        {
                            group.PendingLoads--;
                            loaded.Add(new LoadedRandomAsset
                            {
                                VariantIndex = variant.variant_index,
                                Layer = layer,
                                Asset = asset,
                                Clip = cachedRandomBgm,
                                PrebakedGain = cachedRandomPrebaked,
                            });
                            continue;
                        }
                        AudioClip clip = null;
                        var decodedLocally = false;
                        var prebakedClip = false;
                        if (TryResolveLocalPortableVorbisPath(asset.path, out var localVorbisPath))
                        {
                            var decodeTask = System.Threading.Tasks.Task.Run(() =>
                            {
                                var pcm = LovePlusVorbisDecoder.DecodeToPcm(File.ReadAllBytes(localVorbisPath));
                                if (prebakeBgm)
                                    LovePlusBgmOutputGain.ProcessSamplesInPlace(pcm.Samples);
                                return pcm;
                            });
                            while (!decodeTask.IsCompleted) yield return null;
                            if (group.Stopped) yield break;
                            if (!decodeTask.IsFaulted)
                            {
                                group.PendingLoads--;
                                clip = LovePlusVorbisDecoder.CreateClip(
                                    Path.GetFileNameWithoutExtension(localVorbisPath), decodeTask.Result);
                                decodedLocally = true;
                                prebakedClip = prebakeBgm;
                            }
                            else if (!(decodeTask.Exception?.GetBaseException() is DllNotFoundException))
                            {
                                group.PendingLoads--;
                                group.Stopped = true;
                                PlaybackUnavailable?.Invoke(
                                    group.Bus, group.Selector,
                                    $"asset_decode_failed:{asset.path}:{decodeTask.Exception?.GetBaseException().Message}");
                                yield break;
                            }
                        }
                        if (!decodedLocally)
                        {
                            var uri = ResolveAssetUri(asset.path);
                            using (var request = UnityWebRequestMultimedia.GetAudioClip(
                                uri, AudioType.OGGVORBIS))
                            {
                                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                                yield return request.SendWebRequest();
                                if (RetireCancelledDecode(group, request)) yield break;
                                group.PendingLoads--;
                                if (request.result != UnityWebRequest.Result.Success)
                                {
                                    group.Stopped = true;
                                    PlaybackUnavailable?.Invoke(
                                        group.Bus, group.Selector,
                                        $"asset_load_failed:{asset.path}:{request.error}");
                                    yield break;
                                }
                                clip = DownloadHandlerAudioClip.GetContent(request);
                            }
                        }
                        if (clip == null)
                        {
                            group.Stopped = true;
                            PlaybackUnavailable?.Invoke(
                                group.Bus, group.Selector,
                                $"asset_decode_failed:{asset.path}");
                            yield break;
                        }
                        loaded.Add(new LoadedRandomAsset
                        {
                            VariantIndex = variant.variant_index,
                            Layer = layer,
                            Asset = asset,
                            Clip = clip,
                            PrebakedGain = prebakedClip,
                        });
                        if (group.Bus == ScenarioAudioBus.BackgroundMusic && decodedLocally)
                            RegisterLoadedBgmClip(group, asset.path, clip, prebakedClip);
                        else
                            group.Clips.Add(clip);
                        if (group.Stopped)
                        {
                            yield break;
                        }
                    }
                }
            }

            var selectedAssets = loaded.Where(value => value.VariantIndex == selected.variant_index).ToArray();
            var requiresBoundedChainedDsp = selected.layers.Length > 1 ||
                selected.layers.Any(layer => entry.CanResampleControlFlowLayer(layer.layer_index)) ||
                selectedAssets.Any(value => value.Asset.role == "loop" || value.Asset.role == "intro");
            var startDsp = AudioSettings.dspTime +
                (group.FrameSynchronized || !requiresBoundedChainedDsp ? 0.0 : ChainedScheduleLookaheadSeconds);
            BeginNativeStartEnvelope(group, startDsp);
            var maximumEnd = startDsp;
            foreach (var layer in selected.layers)
            {
                var layerAssets = loaded.Where(value =>
                    value.VariantIndex == selected.variant_index &&
                    value.Layer.layer_index == layer.layer_index).ToArray();
                if (!entry.CanResampleControlFlowLayer(layer.layer_index))
                {
                    if (!ScheduleFixedLayer(
                            group, layer, layerAssets, startDsp, ref maximumEnd))
                    {
                        yield break;
                    }
                    continue;
                }

                var loopStart = startDsp;
                var intro = layerAssets.FirstOrDefault(value => value.Asset.role == "intro");
                if (intro?.Clip != null)
                {
                    var introSource = CreateSource(group, intro.Clip, false, intro.PrebakedGain);
                    group.Sources.Add(introSource);
                    introSource.PlayScheduled(startDsp);
                    loopStart += intro.Clip.length;
                }
                group.HasLoop = true;
                StartCoroutine(ScheduleBoundedControlFlowLoop(
                    group, layer.layer_index, selected.variant_index, loaded, loopStart));
            }
            group.ScheduledEndDsp = group.HasLoop ? double.PositiveInfinity : maximumEnd;
            PlaybackStarted?.Invoke(group.Bus, entry);
        }

        private bool ScheduleFixedLayer(
            PlaybackGroup group,
            LovePlusAudioLayerData layer,
            LoadedRandomAsset[] layerAssets,
            double startDsp,
            ref double maximumEnd)
        {
            var oneShot = layerAssets.FirstOrDefault(value => value.Asset.role == "one_shot");
            if (oneShot?.Clip != null)
            {
                var source = CreateSource(group, oneShot.Clip, false, oneShot.PrebakedGain);
                group.Sources.Add(source);
                source.PlayScheduled(startDsp);
                maximumEnd = Math.Max(maximumEnd, startDsp + oneShot.Clip.length);
                return true;
            }

            var intro = layerAssets.FirstOrDefault(value => value.Asset.role == "intro");
            var loop = layerAssets.FirstOrDefault(value => value.Asset.role == "loop");
            if (loop?.Clip == null)
            {
                group.Stopped = true;
                PlaybackUnavailable?.Invoke(
                    group.Bus, group.Selector,
                    $"layer_{layer.layer_index}_has_no_loop_asset");
                return false;
            }
            var loopStart = startDsp;
            AudioSource introSource = null;
            if (intro?.Clip != null)
            {
                introSource = CreateSource(group, intro.Clip, false, intro.PrebakedGain);
                group.Sources.Add(introSource);
                introSource.PlayScheduled(startDsp);
                loopStart += intro.Clip.length;
            }
                var loopSource = CreateSource(group, loop.Clip, true, loop.PrebakedGain);
                group.Sources.Add(loopSource);
                loopSource.PlayScheduled(loopStart);
                RecordIntroLoopSegment(
                    group,
                    introSource,
                    loopSource,
                    startDsp,
                    intro?.Asset?.path,
                    loop.Asset?.path,
                    intro?.PrebakedGain == true,
                    loop.PrebakedGain,
                    TryResolveLocalPortableVorbisPath(loop.Asset?.path, out _) ||
                    (intro?.Asset?.path != null && TryResolveLocalPortableVorbisPath(intro.Asset.path, out _)));
                group.HasLoop = true;
            return true;
        }

        private IEnumerator ScheduleBoundedControlFlowLoop(
            PlaybackGroup group,
            int layerIndex,
            int initialVariantIndex,
            List<LoadedRandomAsset> loaded,
            double firstLoopDsp)
        {
            const double scheduleAheadSeconds = 0.15;
            var loops = loaded.Where(value =>
                value.Layer.layer_index == layerIndex &&
                value.Layer.loop_source == "bcseq_control_flow" &&
                value.Asset.role == "loop").ToArray();
            var sources = new List<ScheduledLoopSource>();
            var nextDsp = firstLoopDsp;
            var isFirstLoop = true;
            while (!group.Stopped)
            {
                var now = AudioSettings.dspTime;
                if (nextDsp < now)
                {
                    nextDsp = now + 0.02;
                }
                while (!group.Stopped && nextDsp <= now + scheduleAheadSeconds)
                {
                    var choice = isFirstLoop
                        ? loops.Single(value => value.VariantIndex == initialVariantIndex)
                        : loops[UnityEngine.Random.Range(0, loops.Length)];
                    isFirstLoop = false;
                    var slot = sources.FirstOrDefault(value =>
                        value.ReusableAfterDsp <= now && value.PrebakedGain == choice.PrebakedGain);
                    if (slot == null)
                    {
                        slot = new ScheduledLoopSource
                        {
                            Source = CreateSource(group, null, false, choice.PrebakedGain),
                            PrebakedGain = choice.PrebakedGain,
                        };
                        sources.Add(slot);
                        group.Sources.Add(slot.Source);
                    }
                    slot.Source.clip = choice.Clip;
                    slot.Source.PlayScheduled(nextDsp);
                    var endDsp = nextDsp + choice.Clip.length;
                    slot.Source.SetScheduledEndTime(endDsp);
                    slot.ReusableAfterDsp = endDsp;
                    nextDsp = endDsp;
                }
                yield return null;
            }
        }

        private AudioSource CreateSource(PlaybackGroup group, AudioClip clip, bool loop, bool prebakedBgmGain = false)
        {
            AudioSource source;
            if (group.Bus == ScenarioAudioBus.BackgroundMusic)
            {
                source = prebakedBgmGain
                    ? LovePlusBgmOutputGain.CreatePrebakedSource(transform)
                    : LovePlusBgmOutputGain.CreateSource(transform);
            }
            else if (pooledGeneralSources.Count > 0)
            {
                source = pooledGeneralSources.Pop();
            }
            else
            {
                source = gameObject.AddComponent<AudioSource>();
                if (pooledGeneralSourceRegistry.Count < MaxPooledGeneralSources)
                    pooledGeneralSourceRegistry.Add(source);
            }
            sourceLeaseEpochs[source] = sourceLeaseEpochs.TryGetValue(source, out var epoch) ? unchecked(epoch + 1) : 1;
            source.playOnAwake = false;
            source.mute = modeMutedBuses.Contains(group.Bus);
            source.loop = loop;
            source.pitch = 1f;
            source.panStereo = 0f;
            source.clip = clip;
            source.volume = userBusVolumes[group.Bus] *
                group.ArchiveGain * CurrentNativeVolume(group, AudioSettings.dspTime) *
                CurrentStartEnvelope(group, AudioSettings.dspTime);
            source.spatialBlend = 0f;
            return source;
        }

        private void DestroyOutputSource(AudioSource source)
        {
            if (source == null) return;
            if (sourceLeaseEpochs.TryGetValue(source, out var epoch))
                sourceLeaseEpochs[source] = unchecked(epoch + 1);
            if (pooledGeneralSourceRegistry.Contains(source))
            {
                source.Stop();
                source.clip = null;
                source.loop = false;
                source.pitch = 1f;
                source.panStereo = 0f;
                if (!pooledGeneralSources.Contains(source))
                    pooledGeneralSources.Push(source);
                return;
            }
            sourceLeaseEpochs.Remove(source);
            if (source.GetComponent<LovePlusBgmOutputGain>() != null ||
                source.GetComponent<LovePlusPrebakedBgmSource>() != null)
                Destroy(source.gameObject);
            else Destroy(source);
        }

        private void StopGroups(IEnumerable<PlaybackGroup> targets, double fadeMilliseconds)
        {
            foreach (var group in targets)
            {
                // A scene retirement's immediate stop must also retire a
                // previous release; Initialize clears this owner's group list.
                if (group.Stopped && fadeMilliseconds != 0) continue;
                var now = AudioSettings.dspTime;
                var requestedFrames = fadeMilliseconds <= 0 ? 0 :
                    (int)Math.Round(fadeMilliseconds * (60d / 1000d), MidpointRounding.AwayFromZero);
                var releaseFrames = group.NativeStartEnvelope.BeginRelease(requestedFrames, NativeStartEnvelopeFrame(group, now));
                group.NativeStartEnvelopeDsp = now;
                var releaseMilliseconds = Math.Max(0, releaseFrames) * (1000d / 60d);
                group.Stopped = true;
                // The old native sound handle remains alive for its release
                // fade. Update must not destroy its sources on the next frame.
                group.StopReleaseDsp = now +
                    (group.Sources.Any(source => source != null) ? releaseMilliseconds / 1000.0 : 0.0);
                foreach (var source in group.Sources)
                {
                    if (source != null)
                    {
                        StartTrackedFade(source, 0f, releaseMilliseconds, true, group);
                    }
                }
            }
        }

        private void StartTrackedFade(
            AudioSource source,
            float target,
            double durationMilliseconds,
            bool stopAtEnd,
            PlaybackGroup releaseGroup = null)
        {
            if (source == null)
            {
                return;
            }
            // Portable scene teardown also runs from OnDisable. Immediate
            // stops must not start a coroutine on an inactive scene owner.
            if (durationMilliseconds == 0)
            {
                if (releaseGroup != null) releaseGroup.ReleaseGains[source] = 0f;
                source.volume = target;
                if (stopAtEnd) source.Stop();
                return;
            }
            activeFadeCount++;
            StartCoroutine(FadeSource(
                source, target, durationMilliseconds, stopAtEnd, audioGeneration, releaseGroup));
        }

        private IEnumerator FadeSource(
            AudioSource source,
            float target,
            double durationMilliseconds,
            bool stopAtEnd, int generation, PlaybackGroup releaseGroup)
        {
            try
            {
                if (source == null)
                {
                    yield break;
                }
                var expectedEpoch = sourceLeaseEpochs.TryGetValue(source, out var initialEpoch) ? initialEpoch : -1;
                bool IsSameLease() =>
                    source != null &&
                    (expectedEpoch < 0 || (sourceLeaseEpochs.TryGetValue(source, out var currentEpoch) && currentEpoch == expectedEpoch));
                var initial = source.volume;
                var duration = durationMilliseconds / 1000f;
                if (duration > 0)
                {
                    var elapsed = 0f;
                    while (IsSameLease() && (releaseGroup != null ?
                        AudioSettings.dspTime < releaseGroup.StopReleaseDsp : elapsed < duration))
                    {
                        if (releaseGroup != null)
                        {
                            source.volume = SourceVolume(releaseGroup, source, AudioSettings.dspTime);
                        }
                        else
                        {
                            elapsed += Time.unscaledDeltaTime;
                            var amount = Mathf.Clamp01((float)(elapsed / duration));
                            source.volume = Mathf.Lerp(initial, target, amount);
                        }
                        yield return null;
                    }
                }
                if (IsSameLease())
                {
                    if (releaseGroup != null) releaseGroup.ReleaseGains[source] = 0f;
                    source.volume = target;
                    if (stopAtEnd)
                    {
                        source.Stop();
                    }
                }
            }
            finally
            {
                if (generation == audioGeneration) activeFadeCount = Math.Max(0, activeFadeCount - 1);
            }
        }

        private static string ResolveEditorRepositoryPath(string projectRelativePath)
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var direct = Path.GetFullPath(Path.Combine(repository, projectRelativePath));
            if (File.Exists(direct)) return direct;
            const string resourcePrefix = "resource/";
            if (projectRelativePath.StartsWith(resourcePrefix, StringComparison.Ordinal))
            {
                var romCandidate = Path.GetFullPath(Path.Combine(
                    repository, "resource", "rom",
                    projectRelativePath.Substring(resourcePrefix.Length)));
                if (File.Exists(romCandidate)) return romCandidate;
            }
            return direct;
        }

        private static string ResolveAssetUri(string projectRelativePath)
        {
            const string portablePrefix = "resource/audio/portable/";
            if (string.IsNullOrWhiteSpace(projectRelativePath) ||
                !projectRelativePath.StartsWith(portablePrefix, StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"Unexpected LovePlus portable audio path: {projectRelativePath}");
            }
#if UNITY_EDITOR
            return new Uri(ResolveEditorRepositoryPath(projectRelativePath)).AbsoluteUri;
#else
            var relative = projectRelativePath.Substring(portablePrefix.Length).Replace('\\', '/');
            var externalPath = Path.GetFullPath(Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                "audio",
                "portable",
                relative.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(externalPath))
            {
                Debug.Log(
                    "LOVEPLUS_MOBILE_AUDIO_EXTERNAL: " +
                    $"relative={relative}");
                return new Uri(externalPath).AbsoluteUri;
            }
            return ResolveStreamingAssetUri($"LovePlusAudio/{relative}");
#endif
        }

        private static string ResolveRandomRuntimeUri(
            string editorProjectRelativePath,
            string mobileAudioRelativePath)
        {
#if UNITY_EDITOR
            return new Uri(ResolveEditorRepositoryPath(editorProjectRelativePath)).AbsoluteUri;
#else
            var relative = mobileAudioRelativePath.Replace('\\', '/');
            var externalPath = Path.GetFullPath(Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                "audio",
                relative.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(externalPath))
            {
                return new Uri(externalPath).AbsoluteUri;
            }
            return ResolveStreamingAssetUri($"LovePlusAudio/{relative}");
#endif
        }

        public static bool TryGetLocalFilePath(string uriOrPath, out string localPath)
        {
            localPath = null;
            if (string.IsNullOrWhiteSpace(uriOrPath) ||
                uriOrPath.StartsWith("jar:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (uriOrPath.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                if (!Path.IsPathRooted(uriOrPath)) return false;
                localPath = uriOrPath;
                return true;
            }
            if (Uri.TryCreate(uriOrPath, UriKind.Absolute, out var parsed) && parsed.IsFile)
            {
                localPath = parsed.LocalPath;
                return !string.IsNullOrEmpty(localPath);
            }
            return false;
        }

        private static string ResolveStreamingAssetUri(string relativePath)
        {
            var normalized = relativePath.TrimStart('/', '\\').Replace('\\', '/');
            var resolved = LovePlus.Content.LovePlusResources.StreamingPath(normalized);
            if (resolved.IndexOf("://", StringComparison.Ordinal) >= 0 ||
                resolved.StartsWith("jar:", StringComparison.OrdinalIgnoreCase))
            {
                // Android exposes StreamingAssets through a jar:file:// URI.
                return resolved;
            }

            // Standalone players expose a filesystem path. UnityWebRequest
            // otherwise interprets that bare absolute path as a remote URL and can
            // report an unrelated SSL failure even though the asset is local.
            var path = Path.GetFullPath(resolved);
            return new Uri(path).AbsoluteUri;
        }

        private void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            Application.lowMemory += OnLowMemoryTrimBgmCache;
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            Application.lowMemory -= OnLowMemoryTrimBgmCache;
        }

        private void Update()
        {
            if (document == null || applicationPaused)
            {
                return;
            }
            soundEffectPool.Tick(SoundClockMilliseconds);
            backgroundMusic.TickPlayback();
            var dspTime = AudioSettings.dspTime;
            foreach (var values in groups.Values)
            {
                for (var index = values.Count - 1; index >= 0; index--)
                {
                    var group = values[index];
                    UpdateNativeVolume(group, dspTime);
                    UpdatePortableVoices(group, dspTime);
                    if (!group.IsComplete(dspTime))
                    {
                        continue;
                    }
                    foreach (var source in group.Sources)
                    {
                        if (source != null)
                        {
                            DestroyOutputSource(source);
                        }
                    }
                    foreach (var clip in group.Clips)
                    {
                        if (clip != null)
                        {
                            Destroy(clip);
                        }
                    }
                    foreach (var disposable in group.Disposables)
                    {
                        disposable.Dispose();
                    }
                    values.RemoveAt(index);
                }
            }
        }

        private void OnDestroy()
        {
            BindBackgroundMusicVoice(null);
            backgroundMusic.Reset();
            foreach (var values in groups.Values)
            {
                StopGroups(values, 0);
                foreach (var group in values)
                {
                    foreach (var disposable in group.Disposables)
                    {
                        disposable.Dispose();
                    }
                    group.Disposables.Clear();
                }
            }
            foreach (var cachedFont in cachedSoundFonts.Values)
            {
                cachedFont.Pcm?.Dispose();
            }
            cachedSoundFonts.Clear();
            foreach (var clip in cachedUiClips.Values)
            {
                if (clip != null) Destroy(clip);
            }
            cachedUiClips.Clear();
            foreach (var entry in cachedBgmClips.Values)
            {
                if (entry.Clip != null) Destroy(entry.Clip);
                entry.Clip = null;
            }
            cachedBgmClips.Clear();
            pooledGeneralSources.Clear();
            pooledGeneralSourceRegistry.Clear();
            sourceLeaseEpochs.Clear();
            lastTransientUiTime.Clear();
        }

        internal static bool IsCacheableUiEffect(LovePlusAudioEntryData entry) =>
            entry != null &&
            string.Equals(entry.playback_status, "rendered", StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(entry.name) &&
            entry.name.StartsWith("SAR_SE_SYS_", StringComparison.Ordinal) &&
            entry.layers != null &&
            entry.layers.Length > 0 &&
            entry.layers.All(layer => layer?.assets != null &&
                layer.assets.Length == 1 &&
                string.Equals(layer.assets[0].role, "one_shot", StringComparison.Ordinal));

        private bool TryResolveImmediateUiClips(AudioPlaybackRequest request, out AudioClip[] clips)
        {
            clips = null;
            if (!(request.TransientUiEffect || IsCacheableUiEffect(request.Entry)) ||
                request.Layers == null || request.Layers.Length == 0 ||
                !request.Layers.All(layer => layer?.assets != null &&
                    layer.assets.Length == 1 &&
                    string.Equals(layer.assets[0].role, "one_shot", StringComparison.Ordinal)))
            {
                return false;
            }

            var resolved = new AudioClip[request.Layers.Length];
            for (var index = 0; index < request.Layers.Length; index++)
            {
                var path = request.Layers[index].assets[0].path;
                if (!cachedUiClips.TryGetValue(path, out var clip) || clip == null)
                {
                    if (!TryDecodeLocalPortableVorbis(path, out clip))
                        return false;
                    cachedUiClips[path] = clip;
                }
                resolved[index] = clip;
            }
            clips = resolved;
            return true;
        }

        private void ScheduleImmediateUiClips(PlaybackGroup group, LovePlusAudioEntryData entry, AudioClip[] clips)
        {
            var startDsp = AudioSettings.dspTime +
                (group.FrameSynchronized || clips.Length <= 1 ? 0.0 : ChainedScheduleLookaheadSeconds);
            BeginNativeStartEnvelope(group, startDsp);
            var maximumEnd = startDsp;
            var immediatePlay = (group.TransientUiEffect && group.FrameSynchronized) || clips.Length == 1;
            if (immediatePlay && group.TransientUiEffect)
            {
                // Avoid stacking overlapping copies of the same UI click when a weak phone
                // delivers two pointer events back-to-back after a brief frame spike.
                var nowRealtime = Time.realtimeSinceStartupAsDouble;
                if (lastTransientUiTime.TryGetValue(group.Selector, out var previousRealtime) &&
                    nowRealtime - previousRealtime < TransientUiVoiceStealWindowSeconds)
                {
                    var busGroups = groups[group.Bus];
                    for (var i = busGroups.Count - 1; i >= 0; i--)
                    {
                        var existing = busGroups[i];
                        if (!ReferenceEquals(existing, group) && existing.TransientUiEffect &&
                            existing.Selector == group.Selector && !existing.Stopped)
                        {
                            existing.Stopped = true;
                            existing.StopReleaseDsp = startDsp;
                            foreach (var oldSource in existing.Sources)
                                if (oldSource != null) oldSource.Stop();
                        }
                    }
                }
                lastTransientUiTime[group.Selector] = nowRealtime;
            }
            foreach (var clip in clips)
            {
                var source = CreateSource(group, clip, false);
                group.Sources.Add(source);
                if (immediatePlay)
                    source.Play();
                else
                    source.PlayScheduled(startDsp);
                maximumEnd = Math.Max(maximumEnd, startDsp + clip.length);
            }
            group.ScheduledEndDsp = maximumEnd;
            PlaybackStarted?.Invoke(group.Bus, entry);
        }

        private IEnumerator PrewarmUiEffectClips(LovePlusAudioDocument sourceDocument, int generation, int prewarmGen)
        {
            if (sourceDocument?.entries == null) yield break;
            var entries = sourceDocument.entries
                .Where(IsCacheableUiEffect)
                .OrderBy(entry => entry.selector >= 0x01000317u && entry.selector <= 0x01000334u ? 0 : 1)
                .ThenBy(entry => entry.selector)
                .ToArray();
            var localJobs = new List<(string LogicalPath, string LocalPath)>();
            var webPaths = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                foreach (var layer in entry.layers)
                {
                    var path = layer.assets[0].path;
                    if (!seen.Add(path)) continue;
                    if (cachedUiClips.TryGetValue(path, out var existing) && existing != null) continue;
                    if (TryResolveLocalPortableVorbisPath(path, out var localPath))
                        localJobs.Add((path, localPath));
                    else
                        webPaths.Add(path);
                }
            }
            if (localJobs.Count > 0)
            {
                var decodeTask = System.Threading.Tasks.Task.Run(() =>
                {
                    var decoded = new List<(string LogicalPath, string Name, LovePlusVorbisDecoder.DecodedPcm Pcm)>(localJobs.Count);
                    foreach (var job in localJobs)
                    {
                        try
                        {
                            var pcm = LovePlusVorbisDecoder.DecodeToPcm(File.ReadAllBytes(job.LocalPath));
                            decoded.Add((job.LogicalPath, Path.GetFileNameWithoutExtension(job.LocalPath), pcm));
                        }
                        catch (Exception) { }
                    }
                    return decoded;
                });
                while (!decodeTask.IsCompleted) yield return null;
                if (generation != audioGeneration || prewarmGen != uiPrewarmGeneration || decodeTask.IsFaulted) yield break;
                var uploadedThisFrame = 0;
                foreach (var item in decodeTask.Result)
                {
                    if (generation != audioGeneration || prewarmGen != uiPrewarmGeneration) yield break;
                    if (cachedUiClips.TryGetValue(item.LogicalPath, out var existing) && existing != null) continue;
                    var clip = LovePlusVorbisDecoder.CreateClip(item.Name, item.Pcm);
                    cachedUiClips[item.LogicalPath] = clip;
                    if (++uploadedThisFrame >= 2)
                    {
                        uploadedThisFrame = 0;
                        yield return null;
                    }
                }
            }
            foreach (var path in webPaths)
            {
                if (generation != audioGeneration || prewarmGen != uiPrewarmGeneration) yield break;
                if (cachedUiClips.TryGetValue(path, out var existing) && existing != null) continue;
                var uri = ResolveAssetUri(path);
                using (var request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS))
                {
                    ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                    yield return request.SendWebRequest();
                    if (generation != audioGeneration || prewarmGen != uiPrewarmGeneration)
                    {
                        if (request.result == UnityWebRequest.Result.Success)
                        {
                            var stale = DownloadHandlerAudioClip.GetContent(request);
                            if (stale != null) Destroy(stale);
                        }
                        yield break;
                    }
                    if (request.result != UnityWebRequest.Result.Success) continue;
                    var clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip == null) continue;
                    if (cachedUiClips.TryGetValue(path, out existing) && existing != null)
                        Destroy(clip);
                    else
                        cachedUiClips[path] = clip;
                }
            }
        }

        private static bool TryResolveLocalPortableVorbisPath(string projectRelativePath, out string localPath)
        {
            localPath = null;
            const string portablePrefix = "resource/audio/portable/";
            if (string.IsNullOrWhiteSpace(projectRelativePath) ||
                !projectRelativePath.StartsWith(portablePrefix, StringComparison.Ordinal))
            {
                return false;
            }
#if UNITY_EDITOR
            var candidate = ResolveEditorRepositoryPath(projectRelativePath);
            if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
            {
                localPath = candidate;
                return true;
            }
            return false;
#else
            var relative = projectRelativePath.Substring(portablePrefix.Length).Replace('\\', '/');
            var externalPath = Path.GetFullPath(Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                "audio",
                "portable",
                relative.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(externalPath))
            {
                localPath = externalPath;
                return true;
            }
            var streaming = LovePlusResources.StreamingPath($"LovePlusAudio/{relative}");
            if (streaming.IndexOf("://", StringComparison.Ordinal) < 0 &&
                !streaming.StartsWith("jar:", StringComparison.OrdinalIgnoreCase))
            {
                var full = Path.GetFullPath(streaming);
                if (File.Exists(full))
                {
                    localPath = full;
                    return true;
                }
            }
            return false;
#endif
        }

        private static bool TryDecodeLocalPortableVorbis(string projectRelativePath, out AudioClip clip)
        {
            clip = null;
            if (!TryResolveLocalPortableVorbisPath(projectRelativePath, out var localPath)) return false;
            try
            {
                clip = LovePlusVorbisDecoder.Decode(
                    File.ReadAllBytes(localPath),
                    Path.GetFileNameWithoutExtension(localPath));
                return clip != null;
            }
            catch (Exception)
            {
                clip = null;
                return false;
            }
        }

        private bool RetireCancelledDecode(PlaybackGroup group, UnityWebRequest request)
        {
            if (!group.Stopped) return false;
            if (request.result == UnityWebRequest.Result.Success)
            {
                var clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip != null) Destroy(clip);
            }
            return true;
        }

        private void RequireInitialized()
        {
            if (document == null)
            {
                throw new InvalidOperationException("Initialize UnityScenarioAudioSink before playback.");
            }
        }
    }
}
