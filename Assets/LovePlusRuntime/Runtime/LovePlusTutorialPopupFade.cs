namespace LovePlus.Scenario
{
    /// <summary>299290/2997a0: sample the old integer counter, add the raw
    /// frame delta, then publish completion. Body and image use duration2.</summary>
    public sealed class LovePlusTutorialPopupFade
    {
        private readonly bool closing;
        public uint Counter { get; private set; }
        public byte Alpha { get; private set; }
        public bool IsComplete { get; private set; }

        public LovePlusTutorialPopupFade(bool closing)
        {
            this.closing = closing;
            Alpha = closing ? (byte)255 : (byte)0;
        }

        public void Advance(uint frameDelta)
        {
            if (IsComplete) return;
            Alpha = LovePlusTutorialPopupMotionData.Alpha(closing, Counter);
            IsComplete = Counter >= LovePlusTutorialPopupMotionData.Duration;
            Counter = unchecked(Counter + frameDelta);
        }
    }
}
