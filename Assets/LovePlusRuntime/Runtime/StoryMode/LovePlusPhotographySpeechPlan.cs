using System;

namespace LovePlus.Scenario
{
    /// <summary>Original six recognized-word action branches. Plans include the
    /// counter-dependent motion before speech and any selected-voice motion after
    /// the face command. They are not the lower-priority automatic Task88 scheduler.</summary>
    public static partial class LovePlusPhotographySpeechPlan
    {
        public readonly struct Motion
        {
            public readonly int Selector, BlendMilliseconds, DelayMilliseconds;
            public Motion(int selector, int blendMilliseconds, int delayMilliseconds)
            { Selector = selector; BlendMilliseconds = blendMilliseconds; DelayMilliseconds = delayMilliseconds; }
        }
        public sealed class Plan
        {
            public readonly bool RequestsBaseline;
            public readonly int BankOffset, NextAction, HeadState, EyeState, BodyState, BodyTurn;
            private readonly Motion[] before;
            private readonly Motion[][] after;
            private readonly int[] entries;
            private readonly int extraCounterSteps;
            internal Plan(bool baseline, Motion[] before, int bankOffset, int[] entries, Motion[][] after,
                int nextAction, int[] headStates, int extraCounterSteps)
            {
                RequestsBaseline = baseline; this.before = before; BankOffset = bankOffset;
                this.entries = entries; this.after = after; NextAction = nextAction;
                HeadState = headStates[0]; EyeState = headStates[1]; BodyState = headStates[2]; BodyTurn = headStates[3];
                this.extraCounterSteps = extraCounterSteps;
            }
            public Motion[] BeforeVoiceMotions => (Motion[])before.Clone();
            // Uses the bank at the actual +198 + N*188 owner offset. Rebuilding
            // speech candidates must retain slots consumed by another action.
            public Feedback Select(ref uint counter, LovePlusPhotographyVoiceBank bank)
            {
                if (bank == null) throw new ArgumentNullException(nameof(bank));
                counter = unchecked(counter + (uint)extraCounterSteps);
                bank.BeginCandidates();
                for (var i = 0; i < entries.Length; i += 3)
                    bank.Add(new LovePlusPhotographyVoiceBank.Candidate(entries[i], entries[i + 1], entries[i + 2], 0));
                var selected = bank.Select(ref counter);
                var index = 0;
                while (entries[index * 3] != selected.Voice) index++;
                return new Feedback(selected.Voice, selected.Face, selected.FaceSecondary, after[index]);
            }
            public Feedback Select(ref uint counter, ref int previousBankVoice)
            {
                // Run any requested original baseline operation first. Its own
                // counter consumption must not be counted a second time here.
                counter = unchecked(counter + (uint)extraCounterSteps);
                int index, attempts = 0;
                do
                {
                    index = (int)(counter % (uint)(entries.Length / 3));
                    counter = unchecked(counter + 1);
                } while (entries[index * 3] == previousBankVoice && ++attempts < 50);
                previousBankVoice = entries[index * 3];
                return new Feedback(entries[index * 3], entries[index * 3 + 1], entries[index * 3 + 2], after[index]);
            }
        }
        public readonly struct Feedback
        {
            public readonly int Voice, Face, FaceSecondary;
            private readonly Motion[] after;
            internal Feedback(int voice, int face, int faceSecondary, Motion[] after)
            { Voice = voice; Face = face; FaceSecondary = faceSecondary; this.after = after; }
            public Motion[] AfterFaceMotions => (Motion[])after.Clone();
        }
        public static Plan Resolve(int girl, int personality, int reaction, int pose, int action, bool bodyFacing, uint incomingCounter)
        {
            if (girl < 0 || girl > 2 || personality < 0 || personality > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9)
                throw new ArgumentOutOfRangeException();
            int actionIndex;
            switch (action)
            {
                case 300: actionIndex = 0; break;
                case 310: actionIndex = 1; break;
                case 320: actionIndex = 2; break;
                case 350: actionIndex = 3; break;
                case 360: actionIndex = 4; break;
                case 370: actionIndex = 5; break;
                default: throw new NotSupportedException("This Task88 speech action has no restored presentation plan.");
            }
            var selector = incomingCounter >= uint.MaxValue - 1 ? 6 + (int)(uint.MaxValue - incomingCounter) : (int)(incomingCounter % 6);
            var poseClass = pose == 6 || pose == 7 ? 1 : 0;
            var bodyClass = action == 350 && bodyFacing ? 1 : 0;
            var index = ((((((girl * 3 + personality) * 4 + reaction) * 2 + poseClass) * 6 + actionIndex) * 2 + bodyClass) * 8 + selector);
            var plan = Lookup[index];
            if (plan < 0) throw new InvalidOperationException("Missing original photography speech plan.");
            return Plans[plan];
        }
    }
}
