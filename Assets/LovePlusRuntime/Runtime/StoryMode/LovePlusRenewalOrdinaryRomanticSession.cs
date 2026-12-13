namespace LovePlus.Scenario
{
    /// <summary>Ordinary56c7e4, with the current controller heart count rather
    /// than a forced tutorial budget. Completion emits26aaf8's feeling delta.</summary>
    public sealed class LovePlusRenewalOrdinaryRomanticSession : LovePlusRenewalTutorialRomanticSession
    {
        public LovePlusRenewalOrdinaryRomanticSession(int girl, int initialKisses, int context,
            LovePlusRenewalVoiceCatalog voices, LovePlusRenewalRomanticTuning? tuning = null)
            : base(girl, initialKisses, context, voices, false, tuning)
        {
        }

        public void FinishPracticeRound() => EndRound();
        public bool TryFinishFullPracticeRound() => EndRound(fillForPractice: true);
    }
}
