using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusPhotographyActionLoop
    {
        private sealed class Bank
        {
            public readonly int Offset;
            public readonly int[] Entries;
            public Bank(int offset, int[] entries) { Offset = offset; Entries = entries; }
        }
        public static LovePlusPhotographyIdle.Output Advance(LovePlusPhotographyIdle.State state,
            int girl, int personality, int reaction, int pose, byte awareness,
            bool turnSide, bool modelCompleted)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || personality < 0 || personality > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9)
                throw new ArgumentOutOfRangeException();
            var close = pose == 6 || pose == 7;
            var bias = close ? 0 : 1000;
            var action = state.NextAction - bias;
            if (action != 31 && action != 151) throw new NotSupportedException("Unknown original photography repeat action.");
            var output = new LovePlusPhotographyIdle.Output();
            if (action == 151)
            {
                //1fca4c(actor,1), then baseline refresh, precedes timer24 check.
                output.PollReleaseMotion = true;
                if (modelCompleted || state.PreviousMotion != -1 && state.BaselineDelay <= 0)
                {
                    var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                        ref state.PreviousMotion, ref state.BaselineDelay, ref state.Counter);
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value, 1000, 0));
                }
            }
            if (state.ActionTimer > 0) return output;
            var plan = Banks[((((girl * 3 + personality) * 4 + reaction) * 2 + (close ? 1 : 0)) * 2 + (action == 31 ? 0 : 1))];
            if (!state.Banks.TryGetValue(plan.Offset, out var bank))
            { bank = new LovePlusPhotographyVoiceBank(); state.Banks.Add(plan.Offset, bank); }
            bank.BeginCandidates();
            for (var i = 0; i < plan.Entries.Length; i += 4)
                bank.Add(new LovePlusPhotographyVoiceBank.Candidate(plan.Entries[i], plan.Entries[i + 1], plan.Entries[i + 2], (byte)plan.Entries[i + 3]));
            var selected = bank.Select(ref state.Counter);
            output.Voice = selected.Voice; output.Face = selected.Face; output.FaceSecondary = selected.FaceSecondary;
            output.TemporaryFace = true; state.FaceTimer = 2;
            if (action == 31)
            {
                state.TurnSide = turnSide;
                state.Counter = unchecked(state.Counter + 1);
                output.Motions.Add(new LovePlusPhotographySpeechPlan.Motion((close ? 1332 : 1330) + (turnSide ? 1 : 0), 1000, 0));
                state.ActionTimer = 1; state.HeadState = state.EyeState = 80;
                state.NextAction = 32 + bias;
            }
            else
            {
                state.ActionTimer = state.Counter % 3 + 2;
                state.Counter = unchecked(state.Counter + 1);
            }
            return output;
        }
    }
}
