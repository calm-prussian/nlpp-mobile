using System;

namespace LovePlus.Scenario
{
    // Original189cb0/189c54/189d04. A transient bank belongs to one actual
    // Task88 owner; used status survives rebuilding candidates at the same slot.
    public sealed class LovePlusPhotographyVoiceBank
    {
        public readonly struct Candidate
        {
            public readonly int Voice, Face, FaceSecondary;
            public readonly byte UseStatus;
            public Candidate(int voice, int face, int faceSecondary, byte useStatus)
            { Voice = voice; Face = face; FaceSecondary = faceSecondary; UseStatus = useStatus; }
        }
        private readonly Candidate[] candidates = new Candidate[16];
        private readonly byte[] statuses = new byte[16];
        private int count;
        public int PreviousVoice { get; private set; } = -1;
        public int Count => count;
        public LovePlusPhotographyVoiceBank() { BeginCandidates(); }
        public void BeginCandidates()
        {
            count = 0;
            for (var i = 0; i < candidates.Length; i++) candidates[i] = new Candidate(-1, -1, -1, 0);
        }
        public void Add(Candidate candidate)
        {
            candidates[count] = candidate;
            if (statuses[count] != 2) statuses[count] = candidate.UseStatus;
            count = Math.Min(15, count + 1);
        }
        public Candidate Select(ref uint counter)
        {
            if (count == 0) throw new InvalidOperationException("The original photography voice bank has no candidates.");
            int index, attempts = 0;
            do
            {
                index = (int)(counter % (uint)count);
                counter = unchecked(counter + 1);
            } while ((candidates[index].Voice == PreviousVoice || statuses[index] == 2) && ++attempts < 50);
            var selected = candidates[index];
            PreviousVoice = selected.Voice;
            if (statuses[index] == 1) statuses[index] = 2;
            return selected;
        }
        public byte[] CaptureUseStatuses() => (byte[])statuses.Clone();
        // Used only to restore an observed bank belonging to this transient
        // camera task. It does not synthesize a bank from permanent Lover state.
        public void RestoreUseState(int previousVoice, byte[] observedStatuses)
        {
            if (observedStatuses == null || observedStatuses.Length != 16)
                throw new ArgumentException("An original photography bank has sixteen use-status slots.", nameof(observedStatuses));
            if (Array.Exists(observedStatuses, value => value > 2))
                throw new ArgumentException("Unknown original photography voice use status.", nameof(observedStatuses));
            Array.Copy(observedStatuses, statuses, 16);
            PreviousVoice = previousVoice;
        }
    }
}
