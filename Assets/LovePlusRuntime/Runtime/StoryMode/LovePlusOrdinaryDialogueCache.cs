using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // ScriptProcess 3ea3ac case5 -> 5613c0/5612ac/561328. This belongs
    // to the scene owner, not the replaceable script VM or visible text window.
    public sealed class LovePlusOrdinaryDialogueCache
    {
        private SceneDialogueLine saved;
        public bool Enabled { get; private set; } = true;
        public bool Ready => saved != null;
        public string RecordId => saved?.RecordId;
        public int ReplayCount { get; private set; }
        public bool ReplayWaitPending { get; private set; }
        // Meaningful copied prefix plus native NUL, not uninitialized trailing
        // memory. A null value means no proven native bytes for this cache.
        public byte[] NativeTextPrefix => Prefix(saved?.NativeTextUtf8, 511);
        public byte[] NativeSpeakerPrefix => Prefix(saved?.NativeSpeakerUtf8, 24);

        public void Disable() => Enabled = false;
        public void Enable() => Enabled = true;

        public void Capture(SceneDialogueLine line)
        {
            ReplayWaitPending = false;
            if (!Enabled) return;
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (line.VoiceCues == null || line.VoiceCues.Count == 0)
            {
                saved = null;
                return;
            }
            // Original storage holds three tuples, but shipped records include
            // longer lines. Keep a sized copy instead of reproducing its unsafe
            // count-versus-allocation mismatch or breaking playable content.
            saved = Copy(line);
        }

        public bool Replay(IScenarioPresentationSink presentation)
        {
            if (!Enabled || saved == null) return false;
            if (presentation == null) throw new ArgumentNullException(nameof(presentation));
            var line = Copy(saved);
            (presentation as IScenarioVoiceSequenceSink)?.PlayVoiceSequence(line.VoiceCues);
            presentation.ShowDialogue(line);
            ReplayCount++;
            ReplayWaitPending = true;
            return true;
        }

        // 517 is synchronous. The following empty cmdAllWait leaves the scene
        // in state4; a nonempty presentation queue selects its own wait state.
        public ScenarioAsyncTicket TakeReplayWaitTicket(bool hasRegisteredCommands)
        {
            var pending = ReplayWaitPending;
            ReplayWaitPending = false;
            return pending && !hasRegisteredCommands
                ? new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue, label: "Restored interaction dialogue")
                : null;
        }

        public void CancelReplayWait() => ReplayWaitPending = false;

        public static bool ShouldReplay(IReadOnlyList<uint> arguments) =>
            arguments.Count != 2 || arguments[0] != 0;

        private static byte[] Prefix(byte[] encoded, int maximum)
        {
            if (encoded == null) return null;
            var count = Math.Min(maximum, encoded.Length);
            var result = new byte[count + 1];
            Array.Copy(encoded, result, count);
            return result;
        }

        private static SceneDialogueLine Copy(SceneDialogueLine line)
        {
            var cues = new SceneVoiceCue[line.VoiceCues.Count];
            for (var index = 0; index < cues.Length; index++)
            {
                var cue = line.VoiceCues[index] ?? throw new FormatException("Missing dialogue voice cue.");
                cues[index] = new SceneVoiceCue { VoiceId = cue.VoiceId, TimingValue = cue.TimingValue, VoicePath = cue.VoicePath };
            }
            return new SceneDialogueLine
            {
                ObjectId = line.ObjectId, RecordId = line.RecordId, Speaker = line.Speaker, Text = line.Text,
                NativeSpeakerUtf8 = line.NativeSpeakerUtf8 == null ? null : (byte[])line.NativeSpeakerUtf8.Clone(),
                NativeTextUtf8 = line.NativeTextUtf8 == null ? null : (byte[])line.NativeTextUtf8.Clone(),
                VoiceId = line.VoiceId, VoicePath = line.VoicePath, VoiceCues = cues
            };
        }
    }

    public interface IScenarioDialogueCacheSink
    {
        void CacheDispatchedDialogue(SceneDialogueLine line);
    }
}
