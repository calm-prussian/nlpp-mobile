using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed partial class UnityScenarioAudioSink
    {
        private void SetNativeInstanceVolume(ScenarioAudioBus bus, IReadOnlyList<uint> arguments)
        {
            if (bus == ScenarioAudioBus.Environment)
            {
                var command = LovePlusNativeAudioVolumeCommand.Environment(arguments);
                soundEffectPool.SetEnvironmentVolume(command.Gain, command.FadeFrames);
                return;
            }
            var named = LovePlusNativeAudioVolumeCommand.Named(arguments);
            if (!named.Enabled || !document.TryGet(named.Selector, out var entry)) return;
            var now = AudioSettings.dspTime;
            foreach (var group in groups.Values.SelectMany(value => value))
                if (!group.IsComplete(now) && string.Equals(group.Name, entry.name, StringComparison.Ordinal))
                    SetGroupNativeVolume(group, named.Gain, named.FadeFrames);
        }

        private static float CurrentNativeVolume(PlaybackGroup group, double now)
        {
            return group.NativeVolumeEnvelope.AtFrame(NativeEnvelopeFrame(
                group.NativeVolumeEnvelope, group.NativeVolumeStartedDsp, now));
        }

        private void SetGroupNativeVolume(PlaybackGroup group, float gain, short frames)
        {
            var now = AudioSettings.dspTime;
            if (group.IsComplete(now)) return;
            var duration = Math.Max(0, (int)frames);
            group.NativeVolumeEnvelope.Retarget(gain, duration, NativeEnvelopeFrame(
                group.NativeVolumeEnvelope, group.NativeVolumeStartedDsp, now));
            group.NativeVolumeFrom = group.NativeVolumeEnvelope.From;
            // Keep the original instance/manager request separate from the
            // SDK's clamped rendering target (notably signed duck percentages).
            group.NativeVolumeGain = gain;
            group.NativeVolumeFrames = (short)duration;
            group.NativeVolumeStartedDsp = now;
            group.NativeVolumeDurationSeconds = group.NativeVolumeFrames / 60d;
            ApplyGroupVolume(group, now);
        }

        private float SourceVolume(PlaybackGroup group, AudioSource source, double now, bool includeRelease = true)
        {
            var sourceGain = group.SourceGains.TryGetValue(source, out var gain) ? gain : 1f;
            var release = includeRelease && group.ReleaseGains.TryGetValue(source, out var value) ? value : 1f;
            return userBusVolumes[group.Bus] * group.ArchiveGain * sourceGain *
                CurrentNativeVolume(group, now) * CurrentStartEnvelope(group, now) * release;
        }

        private void ApplyGroupVolume(PlaybackGroup group, double now)
        {
            foreach (var source in group.Sources)
                if (source != null) source.volume = SourceVolume(group, source, now);
        }

        private void UpdateNativeVolume(PlaybackGroup group, double now)
        {
            // Release coroutines apply their own factor against the same live
            // instance gain. Volume commands do not become presentation waits.
            if (group.Stopped || group.NativeVolumeDurationSeconds <= 0 && !group.NativeStartEnvelopeUpdating) return;
            ApplyGroupVolume(group, now);
            if (!double.IsNaN(group.NativeStartEnvelopeDsp) && NativeStartEnvelopeFrame(group, now) >= group.NativeStartEnvelope.Frames)
                group.NativeStartEnvelopeUpdating = false;
            if (now >= group.NativeVolumeStartedDsp + group.NativeVolumeDurationSeconds)
                group.NativeVolumeDurationSeconds = 0;
        }

        private static void BeginNativeStartEnvelope(PlaybackGroup group, double scheduledStart)
        {
            if (!double.IsNaN(group.NativeStartEnvelopeDsp)) return;
            group.NativeStartEnvelopeDsp = scheduledStart;
        }

        private static int NativeStartEnvelopeFrame(PlaybackGroup group, double now)
            => NativeEnvelopeFrame(group.NativeStartEnvelope, group.NativeStartEnvelopeDsp, now);

        private static int NativeEnvelopeFrame(LovePlusNativeSoundEnvelope envelope, double startedDsp, double now)
        {
            if (double.IsNaN(startedDsp)) return 0;
            var frames = Math.Max(0, envelope.Frames);
            if (now >= startedDsp + frames / 60d) return frames;
            return (int)Math.Min(int.MaxValue, Math.Max(0d, Math.Floor((now - startedDsp) * 60d)));
        }

        private static float CurrentStartEnvelope(PlaybackGroup group, double now) =>
            group.NativeStartEnvelope.AtFrame(NativeStartEnvelopeFrame(group, now));
    }
}
