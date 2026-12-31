using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed partial class UnityScenarioAudioSink
    {
        private readonly LovePlusNativeSoundEffectPool soundEffectPool = new LovePlusNativeSoundEffectPool();
        private long soundHandleCounter;
        private int audioGeneration;
        private int uiPrewarmGeneration;
        private bool applicationPaused;
        private bool audioDeviceResetPending;
        private long pausedAtMilliseconds;
        private long pausedDurationMilliseconds;
        private double lastKnownDspTime;
        public LovePlusNativeSoundEffectPool SoundEffectPool => soundEffectPool;
        private static long RawRealtimeMilliseconds => (long)(Time.realtimeSinceStartupAsDouble * 1000d);
        private long SoundClockMilliseconds =>
            (applicationPaused ? pausedAtMilliseconds : RawRealtimeMilliseconds) - pausedDurationMilliseconds;

        private void RecordIntroLoopSegment(
            PlaybackGroup group,
            AudioSource introSource,
            AudioSource loopSource,
            double startDsp,
            string introAssetPath = null,
            string loopAssetPath = null,
            bool introPrebaked = false,
            bool loopPrebaked = false,
            bool usesRuntimeCreatedClips = false)
        {
            if (group == null || loopSource?.clip == null) return;
            var lookahead = Math.Max(0.0, startDsp - AudioSettings.dspTime);
            group.IntroLoopSegments.Add(new IntroLoopSegment
            {
                IntroSource = introSource,
                LoopSource = loopSource,
                StartedSoundClockSeconds = SoundClockMilliseconds * 0.001 + lookahead,
                IntroDurationSeconds = introSource?.clip != null ? introSource.clip.length : 0.0,
                LoopDurationSeconds = Math.Max(0.001, loopSource.clip.length),
                IntroAssetPath = introAssetPath,
                LoopAssetPath = loopAssetPath,
                IntroPrebaked = introPrebaked,
                LoopPrebaked = loopPrebaked,
                UsesRuntimeCreatedClips = usesRuntimeCreatedClips,
            });
            lastKnownDspTime = AudioSettings.dspTime;
        }

        private void ResetPauseClockState()
        {
            applicationPaused = false;
            audioDeviceResetPending = false;
            pausedAtMilliseconds = 0;
            pausedDurationMilliseconds = 0;
            lastKnownDspTime = 0;
        }

        public void SetApplicationPaused(bool paused)
        {
            if (applicationPaused != paused)
            {
                if (paused)
                    pausedAtMilliseconds = RawRealtimeMilliseconds;
                else
                    pausedDurationMilliseconds += Math.Max(0L, RawRealtimeMilliseconds - pausedAtMilliseconds);
                applicationPaused = paused;
            }
            bgmVoiceOwner?.SetPaused(paused);
            if (!paused && audioDeviceResetPending)
            {
                audioDeviceResetPending = false;
                RecoverAfterAudioDeviceReset();
            }
        }

        private void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!deviceWasChanged) return;
            // Android/FMOD audio route resets (Bluetooth connect/disconnect, USB audio,
            // AudioPlaybackCapture screen recording) recreate the underlying FMOD::System
            // and zero-fill runtime AudioClip.Create(..., stream: false) buffers whose
            // PCM was only uploaded via SetData. Invalidate cached runtime clips immediately
            // even while paused or before document load so no stale silent clip is reused.
            InvalidateRuntimeAudioCachesOnDeviceReset();
            if (applicationPaused)
            {
                audioDeviceResetPending = true;
                return;
            }
            RecoverAfterAudioDeviceReset();
        }

        private void InvalidateRuntimeAudioCachesOnDeviceReset()
        {
            LovePlus.Content.LovePlusResources.InvalidateRuntimeAudioCaches();
            uiPrewarmGeneration++;

            if (cachedUiClips.Count > 0)
            {
                var staleUiClips = new HashSet<AudioClip>(cachedUiClips.Values.Where(clip => clip != null));
                cachedUiClips.Clear();
                foreach (var values in groups.Values)
                {
                    for (var i = 0; i < values.Count; i++)
                    {
                        var group = values[i];
                        if (group == null) continue;
                        for (var s = 0; s < group.Sources.Count; s++)
                        {
                            var src = group.Sources[s];
                            if (src != null && src.clip != null && staleUiClips.Contains(src.clip))
                            {
                                src.Stop();
                                src.clip = null;
                            }
                        }
                    }
                }
                foreach (var clip in staleUiClips)
                {
                    if (clip == null) continue;
                    if (Application.isPlaying) Destroy(clip);
                    else DestroyImmediate(clip);
                }
            }

            if (cachedBgmClips.Count > 0)
            {
                foreach (var entry in cachedBgmClips.Values)
                {
                    if (entry.ActiveRefCount <= 0)
                    {
                        if (entry.Clip != null)
                        {
                            if (Application.isPlaying) Destroy(entry.Clip);
                            else DestroyImmediate(entry.Clip);
                        }
                        entry.Clip = null;
                    }
                    else
                    {
                        entry.PendingDestroy = true;
                    }
                }
                cachedBgmClips.Clear();
            }
        }

        private void RecoverAfterAudioDeviceReset()
        {
            if (document == null) return;
            if (Application.isPlaying && isActiveAndEnabled)
                StartCoroutine(PrewarmUiEffectClips(document, audioGeneration, ++uiPrewarmGeneration));
            RecoverActiveLoopSourcesAfterDeviceReset();
        }

        private void RecoverActiveLoopSourcesAfterDeviceReset()
        {
            var nowDsp = AudioSettings.dspTime;
            var dspDelta = lastKnownDspTime > 0 && nowDsp + 0.05 < lastKnownDspTime
                ? nowDsp - lastKnownDspTime
                : 0.0;
            lastKnownDspTime = nowDsp;
            var nowSoundClockSeconds = SoundClockMilliseconds * 0.001;

            foreach (var values in groups.Values)
            {
                for (var i = 0; i < values.Count; i++)
                {
                    var group = values[i];
                    if (group.Stopped || !group.HasLoop || group.PendingLoads > 0) continue;
                    if (dspDelta != 0.0)
                    {
                        if (group.NativeVolumeStartedDsp > 0)
                            group.NativeVolumeStartedDsp = Math.Max(0.0, group.NativeVolumeStartedDsp + dspDelta);
                        if (!double.IsNaN(group.NativeStartEnvelopeDsp))
                            group.NativeStartEnvelopeDsp = Math.Max(0.0, group.NativeStartEnvelopeDsp + dspDelta);
                    }

                    var hasRuntimeLoopSegments = false;
                    for (var segIndex = 0; segIndex < group.IntroLoopSegments.Count; segIndex++)
                    {
                        var seg = group.IntroLoopSegments[segIndex];
                        if (seg.UsesRuntimeCreatedClips &&
                            (!string.IsNullOrEmpty(seg.LoopAssetPath) || !string.IsNullOrEmpty(seg.IntroAssetPath)))
                        {
                            hasRuntimeLoopSegments = true;
                            break;
                        }
                    }
                    if (hasRuntimeLoopSegments && Application.isPlaying && isActiveAndEnabled)
                    {
                        StartCoroutine(ReloadRuntimeLoopSegmentsAfterDeviceReset(group, ++group.DeviceResetReloadToken));
                        continue;
                    }

                    var anyPlaying = false;
                    for (var s = 0; s < group.Sources.Count; s++)
                    {
                        var src = group.Sources[s];
                        if (src != null && src.isPlaying) { anyPlaying = true; break; }
                    }
                    if (anyPlaying) continue;

                    if (group.IntroLoopSegments.Count > 0)
                    {
                        ResumeIntroLoopSegments(group, nowDsp, nowSoundClockSeconds);
                        continue;
                    }

                    for (var s = 0; s < group.Sources.Count; s++)
                    {
                        var src = group.Sources[s];
                        if (src != null && src.loop && src.clip != null)
                        {
                            src.volume = SourceVolume(group, src, nowDsp);
                            src.Play();
                        }
                    }
                }
            }
        }

        private void ResumeIntroLoopSegments(PlaybackGroup group, double nowDsp, double nowSoundClockSeconds)
        {
            var resumeDsp = nowDsp + ChainedScheduleLookaheadSeconds;
            for (var segIndex = 0; segIndex < group.IntroLoopSegments.Count; segIndex++)
            {
                var seg = group.IntroLoopSegments[segIndex];
                if (seg.LoopSource == null || seg.LoopSource.clip == null) continue;
                var elapsed = Math.Max(0.0, nowSoundClockSeconds - seg.StartedSoundClockSeconds);
                if (seg.IntroSource != null &&
                    seg.IntroSource.clip != null &&
                    elapsed < seg.IntroDurationSeconds - 0.02)
                {
                    var introClip = seg.IntroSource.clip;
                    var introSample = Mathf.Clamp(
                        (int)(elapsed * introClip.frequency),
                        0,
                        Math.Max(0, introClip.samples - 1));
                    var remainingIntro = Math.Max(
                        0.005,
                        (introClip.samples - introSample) / (double)Math.Max(1, introClip.frequency));
                    seg.IntroSource.Stop();
                    seg.IntroSource.timeSamples = introSample;
                    seg.IntroSource.volume = SourceVolume(group, seg.IntroSource, nowDsp);
                    seg.IntroSource.PlayScheduled(resumeDsp);

                    seg.LoopSource.Stop();
                    seg.LoopSource.timeSamples = 0;
                    seg.LoopSource.volume = SourceVolume(group, seg.LoopSource, nowDsp);
                    seg.LoopSource.PlayScheduled(resumeDsp + remainingIntro);
                }
                else
                {
                    if (seg.IntroSource != null)
                        seg.IntroSource.Stop();
                    var loopClip = seg.LoopSource.clip;
                    var loopElapsed = Math.Max(0.0, elapsed - seg.IntroDurationSeconds) %
                                      Math.Max(0.001, seg.LoopDurationSeconds);
                    var loopSample = Mathf.Clamp(
                        (int)(loopElapsed * loopClip.frequency),
                        0,
                        Math.Max(0, loopClip.samples - 1));
                    seg.LoopSource.Stop();
                    seg.LoopSource.timeSamples = loopSample;
                    seg.LoopSource.volume = SourceVolume(group, seg.LoopSource, nowDsp);
                    seg.LoopSource.Play();
                }
            }
        }

        private System.Collections.IEnumerator ReloadRuntimeLoopSegmentsAfterDeviceReset(
            PlaybackGroup group,
            int reloadToken)
        {
            var segments = group.IntroLoopSegments.ToArray();
            var jobs = new List<(IntroLoopSegment Segment, bool IsIntro, string AssetPath, string LocalPath, bool Prebake)>();
            for (var i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (!seg.UsesRuntimeCreatedClips) continue;
                if (seg.IntroSource != null && !string.IsNullOrEmpty(seg.IntroAssetPath) &&
                    TryResolveLocalPortableVorbisPath(seg.IntroAssetPath, out var introLocal))
                {
                    jobs.Add((seg, true, seg.IntroAssetPath, introLocal, seg.IntroPrebaked));
                }
                if (seg.LoopSource != null && !string.IsNullOrEmpty(seg.LoopAssetPath) &&
                    TryResolveLocalPortableVorbisPath(seg.LoopAssetPath, out var loopLocal))
                {
                    jobs.Add((seg, false, seg.LoopAssetPath, loopLocal, seg.LoopPrebaked));
                }
            }
            if (jobs.Count == 0)
            {
                if (!group.Stopped && reloadToken == group.DeviceResetReloadToken)
                    ResumeIntroLoopSegments(group, AudioSettings.dspTime, SoundClockMilliseconds * 0.001);
                yield break;
            }

            var decodeTask = System.Threading.Tasks.Task.Run(() =>
            {
                var results = new List<(IntroLoopSegment Segment, bool IsIntro, string AssetPath, string Name, bool Prebake, LovePlus.Content.LovePlusVorbisDecoder.NativeDecodedPcm Pcm)>(jobs.Count);
                try
                {
                    foreach (var job in jobs)
                    {
                        var pcm = LovePlus.Content.LovePlusVorbisDecoder.DecodeToNativePcm(System.IO.File.ReadAllBytes(job.LocalPath));
                        try
                        {
                            if (job.Prebake)
                                LovePlusBgmOutputGain.ProcessNativeSamplesInPlace(pcm.Buffer, pcm.SampleCount);
                            results.Add((job.Segment, job.IsIntro, job.AssetPath,
                                System.IO.Path.GetFileNameWithoutExtension(job.LocalPath), job.Prebake, pcm));
                        }
                        catch
                        {
                            pcm.Dispose();
                            throw;
                        }
                    }
                    return results;
                }
                catch
                {
                    foreach (var item in results) item.Pcm?.Dispose();
                    throw;
                }
            });
            while (!decodeTask.IsCompleted) yield return null;
            if (decodeTask.IsFaulted)
            {
                _ = decodeTask.Exception;
                yield break;
            }
            var decodedItems = decodeTask.Result;
            try
            {
                if (this == null || group.Stopped || reloadToken != group.DeviceResetReloadToken)
                    yield break;

                // Stop stale sources before swapping clips and releasing old leases.
                for (var i = 0; i < segments.Length; i++)
                {
                    if (segments[i].IntroSource != null) { segments[i].IntroSource.Stop(); segments[i].IntroSource.clip = null; }
                    if (segments[i].LoopSource != null) { segments[i].LoopSource.Stop(); segments[i].LoopSource.clip = null; }
                }
                for (var i = 0; i < group.Disposables.Count; i++)
                    group.Disposables[i].Dispose();
                group.Disposables.Clear();
                for (var i = 0; i < group.Clips.Count; i++)
                    if (group.Clips[i] != null) Destroy(group.Clips[i]);
                group.Clips.Clear();

                for (var i = 0; i < decodedItems.Count; i++)
                {
                    var item = decodedItems[i];
                    var freshClip = LovePlus.Content.LovePlusVorbisDecoder.CreateClip(item.Name, item.Pcm);
                    if (group.Bus == ScenarioAudioBus.BackgroundMusic)
                        RegisterLoadedBgmClip(group, item.AssetPath, freshClip, item.Prebake);
                    else
                        group.Clips.Add(freshClip);
                    if (item.IsIntro && item.Segment.IntroSource != null)
                    {
                        item.Segment.IntroSource.clip = freshClip;
                        item.Segment.IntroDurationSeconds = freshClip.length;
                    }
                    else if (!item.IsIntro && item.Segment.LoopSource != null)
                    {
                        item.Segment.LoopSource.clip = freshClip;
                        item.Segment.LoopDurationSeconds = Math.Max(0.001, freshClip.length);
                    }
                }
                ResumeIntroLoopSegments(group, AudioSettings.dspTime, SoundClockMilliseconds * 0.001);
            }
            finally
            {
                foreach (var item in decodedItems)
                    item.Pcm?.Dispose();
            }
        }

        private sealed class AudioPlaybackRequest : ILovePlusNativeSoundEffectPlayback
        {
            public UnityScenarioAudioSink Owner;
            public uint Selector;
            public ScenarioAudioBus Bus, RequestedBus;
            public LovePlusAudioEntryData Entry;
            public LovePlusAudioLayerData[] Layers;
            public bool FrameSynchronized, ResampleBounded, PortableScheduler, TransientUiEffect;
            public uint FadeMilliseconds;
            public uint? ReplacementFadeMilliseconds;
            public PlaybackGroup Group;
            private long handle = -1;

            public AudioPlaybackRequest Fresh() => new AudioPlaybackRequest
            {
                Owner = Owner, Selector = Selector, Bus = Bus, RequestedBus = RequestedBus, Entry = Entry, Layers = Layers,
                FrameSynchronized = FrameSynchronized, ResampleBounded = ResampleBounded, PortableScheduler = PortableScheduler,
                FadeMilliseconds = FadeMilliseconds, ReplacementFadeMilliseconds = ReplacementFadeMilliseconds,
                TransientUiEffect = TransientUiEffect
            };

            public long Start(short frames)
            {
                if (Group != null) throw new InvalidOperationException("A sound request cannot start twice.");
                handle = ++Owner.soundHandleCounter;
                Group = Owner.BeginAudioPlayback(this, frames);
                return Group == null ? -1 : handle;
            }
            public bool IsPlaying(long value) => value == handle && Group != null && !Group.IsComplete(AudioSettings.dspTime);
            public void Stop(long value, short frames)
            {
                if (value == handle && Group != null)
                    Owner.StopGroups(new[] { Group }, Math.Max(0, (int)frames) * (1000d / 60d));
            }
            public void SetVolume(long value, float gain, short frames)
            {
                if (value == handle && Group != null) Owner.SetGroupNativeVolume(Group, gain, frames);
            }
        }

        private readonly List<PlaybackGroup> archiveAdmissionScratch = new List<PlaybackGroup>(16);

        private PlaybackGroup BeginAudioPlayback(AudioPlaybackRequest request, short frames)
        {
            LovePlusSoundArchivePlayerRules.Binding? archivePlayer = null;
            if (LovePlusSoundArchivePlayerRules.TryGet(request.Selector, out var binding))
            {
                archivePlayer = binding;
                var now = AudioSettings.dspTime;
                // The archive player is below the game SE bank and the portable
                // buses. Include pending decodes and releasing voices, but a
                // delayed game-bank request does not allocate it until Start.
                archiveAdmissionScratch.Clear();
                foreach (var busList in groups.Values)
                {
                    for (var i = 0; i < busList.Count; i++)
                    {
                        var candidate = busList[i];
                        if (candidate.ArchivePlayer?.Player == binding.Player && !candidate.IsComplete(now))
                            archiveAdmissionScratch.Add(candidate);
                    }
                }
                if (archiveAdmissionScratch.Count > 1)
                {
                    archiveAdmissionScratch.Sort((a, b) =>
                    {
                        var cmp = a.ArchivePlayer.Value.Priority.CompareTo(b.ArchivePlayer.Value.Priority);
                        return cmp != 0 ? cmp : a.PlaybackOrder.CompareTo(b.PlaybackOrder);
                    });
                }
                if (!LovePlusSoundArchivePlayerRules.CanAdmit(binding.Capacity, archiveAdmissionScratch.Count,
                    archiveAdmissionScratch.Count == 0 ? 0 : archiveAdmissionScratch[0].ArchivePlayer.Value.Priority, binding.Priority))
                    return null;
                while (archiveAdmissionScratch.Count >= binding.Capacity)
                {
                    // Original SoundPlayer's terminal voice release has no
                    // script fade. The SE slot retires on its next own Tick.
                    StopGroups(new[] { archiveAdmissionScratch[0] }, 0);
                    archiveAdmissionScratch.RemoveAt(0);
                }
            }
            if (request.RequestedBus == ScenarioAudioBus.BackgroundMusic)
                StopGroups(groups[request.Bus].Where(group => !group.Stopped).ToArray(), 200);
            var immediateUiClips = Application.isPlaying && !request.PortableScheduler && !request.ResampleBounded &&
                TryResolveImmediateUiClips(request, out var resolvedUiClips)
                ? resolvedUiClips
                : null;
            var group = new PlaybackGroup
            {
                Selector = request.Selector, Name = request.Entry.name, Bus = request.Bus, RequestedBus = request.RequestedBus,
                ArchivePlayer = archivePlayer, PlaybackOrder = soundHandleCounter,
                ArchiveGain = request.Entry.ArchiveGain, FrameSynchronized = request.FrameSynchronized,
                NativeFadeInFrames = frames,
                TransientUiEffect = request.TransientUiEffect,
                PendingLoads = immediateUiClips != null ? 0 :
                    request.ResampleBounded ? request.Entry.variants.Sum(variant => variant.layers.Sum(layer => layer.assets.Length)) :
                    request.PortableScheduler ? 1 : request.Layers.Sum(layer => layer.assets.Length),
                ScheduledEndDsp = double.PositiveInfinity,
            };
            group.NativeStartEnvelope.BeginFadeIn(frames);
            group.NativeStartEnvelopeUpdating = frames > 0;
            groups[request.Bus].Add(group);
            // Edit-mode contract tests observe the real request/slot wiring;
            // actual decoding and output are verified separately in Play mode.
            if (Application.isPlaying)
            {
                if (immediateUiClips != null)
                    ScheduleImmediateUiClips(group, request.Entry, immediateUiClips);
                else
                    StartCoroutine(request.PortableScheduler ? LoadAndSchedulePortableRandomSamples(group, request.Entry) :
                        request.ResampleBounded ? LoadAndScheduleBoundedRandom(group, request.Entry) :
                        LoadAndSchedule(group, request.Entry, request.Layers));
            }
            return group;
        }

        private void DispatchAudioRequest(AudioPlaybackRequest request, System.Collections.Generic.IReadOnlyList<uint> arguments,
            bool nativeFootstep)
        {
            uint Arg(int top) => arguments != null && arguments.Count > top ? arguments[arguments.Count - top - 1] : 0;
            if (request.TransientUiEffect) request.Start(0);
            else if (nativeFootstep)
            {
                soundEffectPool.PlayFootsteps(Arg(0), SoundClockMilliseconds, request);
                footstepsActive = true; activeFootstepSelector = request.Selector;
                FootstepsChanged?.Invoke(true, arguments ?? Array.Empty<uint>());
            }
            else if (request.RequestedBus == ScenarioAudioBus.SoundEffect)
                soundEffectPool.Play(request.Selector, Arg(1), Arg(2), SoundClockMilliseconds, request);
            else if (request.RequestedBus == ScenarioAudioBus.Environment)
                soundEffectPool.PlayEnvironment(request.Selector, Arg(1), SoundClockMilliseconds, request);
            else if (request.RequestedBus == ScenarioAudioBus.BackgroundMusic)
                backgroundMusic.Start(request.Selector, Arg(1), true, 127, false, () => request.Fresh());
            else request.Start(0);
        }
    }
}
