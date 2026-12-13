using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Presentation ownership for a renewal voice subscene. Motion/audio use the
    /// current heroine; dialogue never takes the parent scenario's input ticket.
    /// Dialogue resumes only after the real ordered voice sequence finishes.
    /// </summary>
    public sealed class LovePlusRenewalScenePresentation : IScenarioPresentationSink,
        IScenarioVoiceSequenceSink, IScenarioCharacterPresentationSink,
        IScenarioFacePresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFaceColorSink, IScenarioTicketCompletionSource,
        IScenarioMessageVisibilitySink, IScenarioGyroInputProvider, IScenarioNativeMainMotionSink
    {
        private readonly IScenarioPresentationSink target;
        private readonly IScenarioVoiceSequenceSink sequence;
        private readonly IScenarioCharacterPresentationSink character;
        private readonly Func<bool> voicePlaying;
        private readonly Action<uint> requireVoice;
        private readonly Action<SceneDialogueLine> dialogue;

        public LovePlusRenewalScenePresentation(IScenarioPresentationSink target,
            Func<bool> voicePlaying, Action<uint> requireVoice, Action<SceneDialogueLine> dialogue)
        {
            this.target = target ?? throw new ArgumentNullException(nameof(target));
            sequence = target as IScenarioVoiceSequenceSink ?? throw new ArgumentException("Voice sequence owner required.");
            character = target as IScenarioCharacterPresentationSink ?? throw new ArgumentException("Character owner required.");
            this.voicePlaying = voicePlaying ?? throw new ArgumentNullException(nameof(voicePlaying));
            this.requireVoice = requireVoice ?? throw new ArgumentNullException(nameof(requireVoice));
            this.dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
        }

        public bool IsComplete(ScenarioAsyncTicket ticket) =>
            ticket != null && ticket.Kind == ScenarioTicketKind.Dialogue && !voicePlaying();
        public void PlayVoice(uint id) { requireVoice(id); target.PlayVoice(id); }
        public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues)
        {
            foreach (var cue in cues) requireVoice(cue.VoiceId);
            sequence.PlayVoiceSequence(cues);
        }
        public void StopVoiceSequence() => sequence.StopVoiceSequence();
        public void ShowDialogue(SceneDialogueLine line) => dialogue(line);
        public void SetNativeMessageVisibility(ScenarioRuntime owner, byte visible) =>
            (target as IScenarioMessageVisibilitySink)?.SetNativeMessageVisibility(owner, visible);
        public IScenarioGyroInputSource GetGyroInputSource(ScenarioRuntime owner) =>
            (target as IScenarioGyroInputProvider)?.GetGyroInputSource(owner);
        public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
            throw new NotSupportedException("A renewal voice subscene cannot take a parent choice ticket.");
        public void PlayMotion(uint selector, bool queued) => target.PlayMotion(selector, queued);
        public void SetFace(uint selector, bool queued) => target.SetFace(selector, queued);
        public void SetBackground(uint selector) => target.SetBackground(selector);
        public void SetFaceCommand(LovePlusFaceCommand command) =>
            ((IScenarioFacePresentationSink)target).SetFaceCommand(command);
        public void UnlockFaceColor() => (target as IScenarioFaceColorSink)?.UnlockFaceColor();
        public void SetCharacterVisible(bool visible, IReadOnlyList<uint> args) => character.SetCharacterVisible(visible, args);
        public void PlayMotionCommand(uint selector, bool queued, IReadOnlyList<uint> args) => character.PlayMotionCommand(selector, queued, args);
        public void RequestNativeMainMotion(ScenarioRuntime process, uint selector, IReadOnlyList<uint> args, bool force)
        {
            if (target is IScenarioNativeMainMotionSink native) native.RequestNativeMainMotion(process, selector, args, force);
            else character.PlayMotionCommand(selector, false, args);
        }
        public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> args) =>
            ((IScenarioMotionQueuePresentationSink)target).EnqueueMotionCommand(selector, args);
        public void SetMotionRegionControl(ScenarioMotionRegion region, IReadOnlyList<uint> args) => character.SetMotionRegionControl(region, args);
        public void SetFaceTowardCamera(bool enabled, uint milliseconds) => character.SetFaceTowardCamera(enabled, milliseconds);
        public void SetEyesTowardCamera(bool enabled, uint milliseconds = 0) => character.SetEyesTowardCamera(enabled, milliseconds);
        public void SetEyeDirection(int direction) => character.SetEyeDirection(direction);
        public void ConfigureMouth(IReadOnlyList<uint> args) => character.ConfigureMouth(args);
    }
}
