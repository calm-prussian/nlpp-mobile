using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed partial class UnityScenarioPresentationSink
    {
        private UnityScenarioVoicePlayback voicePlayback;
        public Func<uint, uint?> SpecialVoiceResolver { get; set; }
        public event Action<uint, uint?> NameVoiceResolved;
        public UnityScenarioVoicePlayback VoicePlayback => voicePlayback;
        public AudioSource ActiveVoiceSource => voicePlayback != null && voicePlayback.CurrentSource != null ? voicePlayback.CurrentSource : voiceSource;
        public bool IsVoiceSequencePlaying => voicePlayback != null ? voicePlayback.IsBusy : voiceSource != null && voiceSource.isPlaying;
        private AudioClip ResolveVoice(uint selector) => VoiceResolver?.Invoke(selector) ??
            LovePlus.Content.LovePlusResources.Load<AudioClip>($"{voiceResourcesPrefix}{selector:D6}");
        private void QueueVoice(uint selector, uint delay, int volume, int tag, bool append)
        {
            if (LovePlusNativeNameVoice.IsReserved(selector))
            {
                if (SpecialVoiceResolver == null)
                    throw new NotSupportedException("Reserved native voice has no bound name-call scene owner.");
                var resolved = SpecialVoiceResolver(selector);
                NameVoiceResolved?.Invoke(selector, resolved);
                if (!resolved.HasValue) return;
                selector = resolved.Value;
                volume = 127; //3e9ccc ignores the supplied volume for name voices.
            }
            VoiceRequested?.Invoke(LovePlusNativeVoiceQueue.NormalizeVoiceId(selector));
            voicePlayback?.Enqueue(selector, delay, volume, tag, append, ResolveVoice, id => VoiceStarted?.Invoke(id));
        }
        // Direct port UI playback preserves its replace-primary-group policy.
        // Native8 and formal SceneData use the audited append producer below.
        public void PlayVoice(uint voiceId) => QueueVoice(voiceId, 0, 127, 0, false);
        public void PlayVoiceCommand(uint voiceId, IReadOnlyList<uint> arguments)
        {
            uint Arg(int top, uint fallback) => arguments != null && arguments.Count > top ? arguments[arguments.Count - top - 1] : fallback;
            QueueVoice(voiceId, Arg(1, 0), unchecked((sbyte)Arg(2, 127)), unchecked((short)Arg(3, 0)), true);
        }
        public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues)
        {
            if (cues == null) return;
            foreach (var cue in cues)
                if (cue == null || cue.TimingValue < 0 || cue.TimingValue > uint.MaxValue)
                    throw new FormatException("SceneData voice cue has an invalid raw32 timing value.");
            foreach (var cue in cues) QueueVoice(cue.VoiceId, (uint)cue.TimingValue, 127, 0, true);
        }
        public void StopVoiceSequence()
        {
            voicePlayback?.StopAll();
            if (voiceSource != null) voiceSource.Stop();
        }
        public void SetVoiceSequencePaused(bool paused) => voicePlayback?.SetPaused(paused);
        public void RetireVoicePlayback() => voicePlayback?.Retire();
        public bool ReferencesVoiceClip(AudioClip clip) => voicePlayback?.ReferencesClip(clip) == true;
        public ScenarioAsyncTicket CreateVoiceWaitTicket() => voicePlayback?.CreateWaitTicket();
        private void OnDisable() => StopVoiceSequence();
    }
}
