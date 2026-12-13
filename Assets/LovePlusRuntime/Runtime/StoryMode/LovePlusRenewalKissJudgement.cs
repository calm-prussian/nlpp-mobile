using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// The ordinary input judgement in 56b3c0, after its environment/forced-end
    /// gates. The full scene owner must check those gates before applying this
    /// value. Scene result (+12b) is distinct from tutorial result (+284).
    /// </summary>
    public readonly struct LovePlusRenewalKissJudgement
    {
        private LovePlusRenewalKissJudgement(int feedback, int tutorialResult, int scoreDelta,
            int goodIncrement, int badIncrement, bool replaceGoodWithThree)
        {
            Feedback = feedback;
            TutorialResult = tutorialResult;
            ScoreDelta = scoreDelta;
            GoodIncrement = goodIncrement;
            BadIncrement = badIncrement;
            ReplaceGoodWithThree = replaceGoodWithThree;
        }

        public int Feedback { get; } // native +264: 0 perfect, 1 timing, 2 mismatch
        public int TutorialResult { get; } // native +284; -1 preserves the previous value
        public int ScoreDelta { get; }
        public int GoodIncrement { get; }
        public int BadIncrement { get; }
        public bool ReplaceGoodWithThree { get; }

        public static LovePlusRenewalKissJudgement Evaluate(int inputKind, int cue,
            bool cueWindowStarted, bool cueWindowEnded, bool shortKiss)
        {
            if (inputKind < 0 || inputKind > 4) throw new ArgumentOutOfRangeException(nameof(inputKind));
            if (cue < 0 || cue > 4) throw new ArgumentOutOfRangeException(nameof(cue));
            // 56b3c0 checks timers 6 and 7 independently. Dragging off can
            // shorten timer 7 while timer 6 is still waiting to start.
            // 56bc20..56bc7c: short-kiss +23d bypasses ordinary matching only
            // AFTER a real accepted input. game_data+2e0 / native+7e850 = 1.
            if (shortKiss)
                return new LovePlusRenewalKissJudgement(0, -1, 1, 0, 0, true);
            if (inputKind == cue)
            {
                if (cueWindowStarted && !cueWindowEnded)
                    return new LovePlusRenewalKissJudgement(0, 0, 1, 1, 0, false);
                return new LovePlusRenewalKissJudgement(1, 2, 0, 1, 0, false);
            }
            var tutorialResult = cue == 3 && inputKind != 4 || cue == 4 && inputKind != 3 ? 3 : 1;
            return new LovePlusRenewalKissJudgement(2, tutorialResult, 0, 0, 1, false);
        }
    }
}
