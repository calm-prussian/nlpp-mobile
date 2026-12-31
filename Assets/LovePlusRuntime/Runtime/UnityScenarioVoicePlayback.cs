using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario
{
    // Presentations sharing the original dialogue-source identity share one
    // voice manager. The source remains the user's volume/mute template.
    public sealed class UnityScenarioVoicePlayback : MonoBehaviour
    {
        private sealed class Output
        {
            public GameObject Host;
            public AudioSource Source;
            public AudioClip Clip;
            public float Gain = 1, From = 1, Target = 1;
            public long FadeStart;
            public double FadeMilliseconds;
        }
        private sealed class Request : ILovePlusNativeVoicePlayback
        {
            public UnityScenarioVoicePlayback Owner;
            public AudioClip Clip;
            public uint Selector;
            public Action<uint> OnStarted;
            public bool IsReady => Clip != null;
            public bool Acquire() => Clip != null;
            public void Release() { }
            public long Start() => Clip == null ? -1 : Owner.StartOutput(Clip);
            public bool IsPlaying(long handle) => Owner.outputs.TryGetValue(handle, out var output) && output.Source != null && output.Source.isPlaying;
            public void SetVolume(long handle, float gain, short frames) => Owner.SetGain(handle, gain, frames);
            public void Stop(long handle) { if (Owner.outputs.TryGetValue(handle, out var output) && output.Source != null) output.Source.Stop(); }
            public void Started(uint selector, short tag)
            {
                Owner.CurrentSource = Owner.lastStarted;
                Owner.NativeVoiceStarted?.Invoke();
                OnStarted?.Invoke(selector);
            }
            public void Finished(uint selector, short tag) { }
        }
        private const int MaxPooledOutputChannels = 4;
        private AudioSource template, lastStarted;
        private readonly Dictionary<long, Output> outputs = new Dictionary<long, Output>();
        private readonly Stack<Output> pooledOutputs = new Stack<Output>(MaxPooledOutputChannels);
        private readonly List<long> finishedHandles = new List<long>(8);
        private readonly HashSet<long> waits = new HashSet<long>();
        private long nextHandle, pausedAt, pausedMilliseconds;
        private bool paused;
        public LovePlusNativeVoiceQueue Queue { get; } = new LovePlusNativeVoiceQueue();
        public AudioSource CurrentSource { get; private set; }
        public event Action NativeVoiceStarted;
        public event Action<bool> NativeVoicePolled;
        public bool IsBusy => Queue.IsBusy || (template != null && template.isPlaying);
        private static long Clock => (long)(Time.realtimeSinceStartupAsDouble * 1000d);
        private long Now => (paused ? pausedAt : Clock) - pausedMilliseconds;

        public static UnityScenarioVoicePlayback Find(AudioSource source) => source == null ? null :
            source.GetComponents<UnityScenarioVoicePlayback>().FirstOrDefault(owner => owner.template == source);

        public static UnityScenarioVoicePlayback GetOrCreate(AudioSource source)
        {
            if (source == null) return null;
            var owner = Find(source) ?? source.gameObject.AddComponent<UnityScenarioVoicePlayback>();
            if (owner.template == null) owner.template = source;
            return owner;
        }

        public void Enqueue(uint rawSelector, uint delay, int volume, int tag, bool append,
            Func<uint, AudioClip> resolve, Action<uint> onStarted)
        {
            var selector = LovePlusNativeVoiceQueue.NormalizeVoiceId(rawSelector);
            var clip = resolve?.Invoke(selector);
            if (clip == null)
            {
                if (unchecked(rawSelector + 0x10000u) <= 0x12)
                    throw new NotSupportedException("Reserved native voice needs its name-call scene owner: 0x" + rawSelector.ToString("x8"));
                Debug.LogWarning("LOVEPLUS_NATIVE_VOICE_UNAVAILABLE: selector=" + selector);
            }
            Queue.Enqueue(selector, delay, volume, tag, append, Now,
                new Request { Owner = this, Clip = clip, Selector = selector, OnStarted = onStarted });
        }

        public ScenarioAsyncTicket CreateWaitTicket()
        {
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Audio, (uint)ScenarioAudioWaitKind.Voice, "nativeVoiceQueue");
            waits.Add(ticket.Id); return ticket;
        }
        public bool OwnsTicket(ScenarioAsyncTicket ticket) => ticket != null && waits.Contains(ticket.Id);
        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (!OwnsTicket(ticket) || IsBusy) return false;
            waits.Remove(ticket.Id); return true;
        }
        public bool ReferencesClip(AudioClip clip) => clip != null &&
            (outputs.Values.Any(output => output.Clip == clip) || Queue.Slots.Any(slot => (slot.Playback as Request)?.Clip == clip));

        private long StartOutput(AudioClip clip)
        {
            Output output = null;
            while (pooledOutputs.Count > 0 && output == null)
            {
                var candidate = pooledOutputs.Pop();
                if (candidate.Host != null && candidate.Source != null)
                    output = candidate;
            }

            GameObject host;
            AudioSource source;
            if (output != null)
            {
                host = output.Host;
                source = output.Source;
                if (!host.activeSelf)
                    host.SetActive(true);
            }
            else
            {
                host = new GameObject("Voice Output Channel");
                host.transform.SetParent(transform, false);
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                output = new Output { Host = host, Source = source };
            }

            output.Clip = clip;
            output.Gain = output.From = output.Target = 1f;
            output.FadeStart = 0;
            output.FadeMilliseconds = 0d;

            source.clip = clip;
            source.spatialBlend = template == null ? 0 : template.spatialBlend;
            source.outputAudioMixerGroup = template == null ? null : template.outputAudioMixerGroup;
            source.pitch = template == null ? 1 : template.pitch;
            source.volume = template == null ? 1 : template.volume;
            source.mute = template != null && template.mute;

            LovePlusTitleVoiceOutputGain titleVoiceGain = null;
            var wantTitleBoost = template != null &&
                                 template.TryGetComponent(out titleVoiceGain) &&
                                 titleVoiceGain.BoostActive;
            if (wantTitleBoost)
            {
                if (!host.TryGetComponent<LovePlusTitleVoiceChannelGain>(out var channelGain))
                    channelGain = host.AddComponent<LovePlusTitleVoiceChannelGain>();
                channelGain.Bind(titleVoiceGain);
                channelGain.enabled = true;
            }
            else if (host.TryGetComponent<LovePlusTitleVoiceChannelGain>(out var staleChannelGain))
            {
                if (Application.isPlaying) Destroy(staleChannelGain);
                else DestroyImmediate(staleChannelGain);
            }

            if (Application.isPlaying) { source.Play(); if (paused) source.Pause(); }
            var handle = ++nextHandle; outputs.Add(handle, output);
            lastStarted = source;
            return handle;
        }
        private void SetGain(long handle, float gain, short frames)
        {
            if (!outputs.TryGetValue(handle, out var output)) return;
            output.From = output.Gain; output.Target = Mathf.Clamp01(gain);
            output.FadeStart = Now; output.FadeMilliseconds = Math.Max(0, (int)frames) * (1000d / 60d);
            if (frames <= 0) output.Gain = output.Target;
            if (output.Source != null) output.Source.volume = (template == null ? 1 : template.volume) * output.Gain;
        }
        public void StopAll(uint fade = 0)
        {
            SetPaused(false);
            if (template != null) template.Stop();
            Queue.StopAll(fade, Now);
        }
        public void SetPaused(bool value)
        {
            if (paused == value) return;
            if (value) pausedAt = Clock;
            else pausedMilliseconds += Clock - pausedAt;
            paused = value;
            if (template != null) { if (value) template.Pause(); else template.UnPause(); }
            foreach (var output in outputs.Values)
                if (output.Source != null) { if (value) output.Source.Pause(); else output.Source.UnPause(); }
        }
        private void Update()
        {
            if (paused) return;
            var now = Now;
            foreach (var output in outputs.Values)
            {
                var amount = output.FadeMilliseconds <= 0 ? 1f : Mathf.Clamp01((float)((now - output.FadeStart) / output.FadeMilliseconds));
                output.Gain = Mathf.Lerp(output.From, output.Target, amount);
                if (output.Source != null)
                { output.Source.volume = (template == null ? 1 : template.volume) * output.Gain; output.Source.mute = template != null && template.mute; }
            }
            Queue.Tick(now);
            NativeVoicePolled?.Invoke(Queue.LastUpdateHadActiveVoice);
            finishedHandles.Clear();
            foreach (var pair in outputs)
            {
                if (pair.Value.Source != null && pair.Value.Source.isPlaying) continue;
                finishedHandles.Add(pair.Key);
            }
            for (var i = 0; i < finishedHandles.Count; i++)
            {
                var key = finishedHandles[i];
                if (!outputs.TryGetValue(key, out var finished)) continue;
                outputs.Remove(key);
                if (ReferenceEquals(CurrentSource, finished.Source))
                    CurrentSource = null;
                if (ReferenceEquals(lastStarted, finished.Source))
                    lastStarted = null;
                if (finished.Host != null && finished.Source != null && pooledOutputs.Count < MaxPooledOutputChannels)
                {
                    finished.Source.Stop();
                    finished.Source.clip = null;
                    finished.Clip = null;
                    finished.Host.SetActive(false);
                    pooledOutputs.Push(finished);
                }
                else if (finished.Host != null)
                {
                    Destroy(finished.Host);
                }
                else if (finished.Source != null)
                {
                    Destroy(finished.Source);
                }
            }
            if (CurrentSource == null) CurrentSource = template != null && template.isPlaying ? template : null;
        }
        public void Retire()
        {
            SetPaused(false); Queue.Reset(); waits.Clear();
            foreach (var output in outputs.Values)
            {
                if (output.Source != null) output.Source.Stop();
                if (output.Host != null) { if (Application.isPlaying) Destroy(output.Host); else DestroyImmediate(output.Host); }
                else if (output.Source != null) { if (Application.isPlaying) Destroy(output.Source); else DestroyImmediate(output.Source); }
            }
            while (pooledOutputs.Count > 0)
            {
                var pooled = pooledOutputs.Pop();
                if (pooled.Source != null) pooled.Source.Stop();
                if (pooled.Host != null) { if (Application.isPlaying) Destroy(pooled.Host); else DestroyImmediate(pooled.Host); }
                else if (pooled.Source != null) { if (Application.isPlaying) Destroy(pooled.Source); else DestroyImmediate(pooled.Source); }
            }
            outputs.Clear(); finishedHandles.Clear(); CurrentSource = lastStarted = null;
            if (template != null) template.Stop();
            NativeVoicePolled?.Invoke(false);
        }
        private void OnDisable() => Retire();
        private void OnDestroy() => Retire();
    }
}
