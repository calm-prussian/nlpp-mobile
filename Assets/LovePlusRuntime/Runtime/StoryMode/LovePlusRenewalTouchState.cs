using System;

namespace LovePlus.Scenario
{
    // Scalar owner fields of 56d5e0. This is a live interaction snapshot, not
    // a replacement for persistent relationship or original scene identities.
    [Serializable]
    public sealed class LovePlusRenewalTouchState
    {
        public int State, NextState = 2, Result, PendingResult, Phase, TutorialResult;
        public int Score, Budget, Attempts, Level, Context, Timeouts;
        public int SensitiveRun, SamePartRun, LastPart, MildRun, SensitiveMildRun;
        public int FailureReason, Part, Reaction, SavedScore, FeelingDelta;
        public bool HardFailure, FailureFlag;
        public LovePlusRenewalTouchState Copy() => (LovePlusRenewalTouchState)MemberwiseClone();

        // 56d5e0 state1 after real hit sampling and 56b360 part selection.
        public void ApplyAcceptedPart(int part, bool tutorial)
        {
            if (part < 0 || part > 10) throw new ArgumentOutOfRangeException(nameof(part));
            if (Context < 0 || Context > 4 || Level < 0 || Level > 4)
                throw new InvalidOperationException("Unknown original touch context or score level.");
            Attempts++;
            Timeouts = 0;
            Part = part;
            var delta = LovePlusRenewalParameters.At(0xcc + Context * 40 + part * 4);
            Score += (int)delta;
            SensitiveRun = part == 7 || part == 8 ? SensitiveRun + 1 : 0;
            SamePartRun = LastPart == part ? SamePartRun + 1 : 0;
            LastPart = part;
            var mild = MildRun;
            var sensitiveMild = SensitiveMildRun;
            MildRun = 0;
            SensitiveMildRun = 0;
            FeelingDelta = 0;
            var penalty = (int)LovePlusRenewalParameters.At(0x1f4);
            if (SensitiveRun >= 3)
            {
                TutorialResult = 2; HardFailure = true; State = 12; FailureReason = 0; Score += penalty;
            }
            else if (SamePartRun > 1)
            {
                TutorialResult = 2; State = 8; FailureReason = 4; Score += penalty;
            }
            else if (Context == 4)
            {
                TutorialResult = 0; State = 7; FailureReason = 1; Score += penalty;
                if (!tutorial) FeelingDelta = -8;
            }
            else if (delta >= LovePlusRenewalParameters.At(0x198 + Level * 4))
            {
                Reaction = 0;
                if (!tutorial) FeelingDelta = 4;
                State = 10;
            }
            else if (delta > LovePlusRenewalParameters.At(0x1c0 + Level * 4))
            {
                Reaction = 1;
                if (!tutorial) FeelingDelta = 2;
                State = 10;
            }
            else if (delta > LovePlusRenewalParameters.At(0x1d4 + Level * 4))
            {
                Reaction = 2;
                if (!tutorial) FeelingDelta = 2;
                State = 10;
            }
            else
            {
                MildRun = mild + 1;
                SensitiveMildRun = part == 7 || part == 8 ? sensitiveMild + 1 : 0;
                if (SensitiveMildRun >= 2)
                {
                    Score += penalty;
                    TutorialResult = 2; HardFailure = true; FailureReason = 2; State = 12;
                }
                else
                {
                    var repeated = MildRun > LovePlusRenewalParameters.At(0x1e8);
                    Reaction = repeated ? 4 : 3;
                    Score += (int)LovePlusRenewalParameters.At(repeated ? 0x1f4 : 0x1ec);
                    State = 10;
                }
            }
            Level = LevelForScore(Score);
        }

        public static int LevelForScore(int score)
        {
            if (score >= LovePlusRenewalParameters.At(0x204)) return 4;
            if (score >= LovePlusRenewalParameters.At(0x200)) return 3;
            if (score >= LovePlusRenewalParameters.At(0x1fc)) return 2;
            return score >= LovePlusRenewalParameters.At(0x1f8) ? 1 : 0;
        }
    }
}
