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
        private bool applicationPaused;
        private bool audioDeviceResetPending;
        private long pausedAtMilliseconds;
        private long pausedDurationMilliseconds;
        public LovePlusNativeSoundEffectPool SoundEffectPool => soundEffectPool;
        private static long RawRealtimeMilliseconds => (long)(Time.realtimeSinceStartupAsDouble * 1000d);
        private long SoundClockMilliseconds =>
            (applicationPaused ? pausedAtMilliseconds : RawRealtimeMilliseconds) - pausedDurationMilliseconds;

        private void ResetPauseClockState()
        {
            applicationPaused = false;
            audioDeviceResetPending = false;
            pausedAtMilliseconds = 0;
            pausedDurationMilliseconds = 0;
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
                RecoverActiveLoopSourcesAfterDeviceReset();
            }
        }

        private void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!deviceWasChanged || document == null) return;
            if (applicationPaused)
            {
                audioDeviceResetPending = true;
                return;
            }
            RecoverActiveLoopSourcesAfterDeviceReset();
        }

        private void RecoverActiveLoopSourcesAfterDeviceReset()
        {
            foreach (var values in groups.Values)
            {
                for (var i = 0; i < values.Count; i++)
                {
                    var group = values[i];
                    if (group.Stopped || !group.HasLoop || group.PendingLoads > 0) continue;
                    var anyPlaying = false;
                    for (var s = 0; s < group.Sources.Count; s++)
                    {
                        var src = group.Sources[s];
                        if (src != null && src.isPlaying) { anyPlaying = true; break; }
                    }
                    if (anyPlaying) continue;
                    for (var s = 0; s < group.Sources.Count; s++)
                    {
                        var src = group.Sources[s];
                        if (src != null && src.loop && src.clip != null)
                        {
                            src.volume = SourceVolume(group, src, AudioSettings.dspTime);
                            src.Play();
                        }
                    }
                }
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
