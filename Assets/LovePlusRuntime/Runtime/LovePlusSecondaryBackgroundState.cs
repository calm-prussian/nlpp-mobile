namespace LovePlus.Scenario
{
    public enum LovePlusSecondaryBackgroundKind
    {
        None,
        SolidBlack,
        SolidWhite,
        ScrollingPattern,
        NativeBackground,
    }

    // E9 +20a is independent of the primary scene selection (+208).
    public sealed class LovePlusSecondaryBackgroundState
    {
        public const short ScrollingPatternSelector = 11076;
        public const uint ScrollingPatternTexture = 0x14f80005;
        public const uint ScrollingPatternGroundTexture = 0x14f80002;
        public const float PatternPeriod = 72f;
        public const float PatternWidth = 1024f;
        public const float PatternHeight = 768f;
        private int pendingPresentationTicks;

        public short Selector { get; private set; } = -1;
        public bool LowerLcdRequested { get; private set; }
        public short PresentedSelector { get; private set; } = -1;
        public float PatternX { get; private set; }
        public float PatternY { get; private set; }
        public LovePlusSecondaryBackgroundKind Kind => KindOf(Selector);
        public LovePlusSecondaryBackgroundKind PresentedKind => KindOf(PresentedSelector);

        private static LovePlusSecondaryBackgroundKind KindOf(short selector) => selector switch
        {
            -1 => LovePlusSecondaryBackgroundKind.None,
            11104 => LovePlusSecondaryBackgroundKind.SolidBlack,
            11105 => LovePlusSecondaryBackgroundKind.SolidWhite,
            ScrollingPatternSelector => LovePlusSecondaryBackgroundKind.ScrollingPattern,
            _ => LovePlusSecondaryBackgroundKind.NativeBackground,
        };

        public void SelectFromScript(uint rawSelector)
        {
            // 5b17b0 compares the solids at full width before passing a
            // signed halfword to 35deec for the regular background domain.
            var selector = unchecked((short)rawSelector);
            if (rawSelector is 11104 or 11105 || selector is >= 10001 and <= 11076 or
                >= 11078 and <= 11103 or >= 20000 and <= 20196 or >= 25000 and <= 25005 or 30000)
                RequestPresentation(selector);
        }

        // 5b1504 applies the regular lower pattern when selecting a dynamic scene.
        public void SelectForDynamicScene() => RequestPresentation(ScrollingPatternSelector);

        private void RequestPresentation(short selector)
        {
            Selector = selector;
            pendingPresentationTicks = 2;
        }

        // 14ae24 updates position before the plane routing gate. A ready
        // resident bank clears its two loading flags on consecutive actor ticks.
        public void AdvancePresentation(ulong elapsedNanoseconds, bool hasRenderDestination)
        {
            if (PresentedSelector == ScrollingPatternSelector)
            {
                var seconds = (float)(elapsedNanoseconds / 1000000UL) * .001f;
                PatternX += 30f * seconds;
                PatternY -= 30f * seconds;
                if (PatternX >= PatternPeriod) PatternX -= PatternPeriod;
                if (PatternY <= -PatternPeriod) PatternY += PatternPeriod;
            }
            if (pendingPresentationTicks == 0 || --pendingPresentationTicks != 0 || !hasRenderDestination)
                return;
            PresentedSelector = Selector;
            ResetPatternPhase();
        }

        // 14b608 refreshes the mapped plane whenever the live render route is set.
        public void ResetPatternPhase()
        {
            PatternX = 0f;
            PatternY = 0f;
        }

        // 6ba7f4 sets +45 before the actors re-evaluate their LCD routing.
        public void SetLowerLcdRequested(bool enabled) => LowerLcdRequested = enabled;

        public void Retire()
        {
            Selector = -1;
            PresentedSelector = -1;
            pendingPresentationTicks = 0;
            LowerLcdRequested = false;
            ResetPatternPhase();
        }
    }

    public interface IScenarioSecondaryBackgroundSink
    {
        void SetSecondaryBackground(uint rawSelector);
        void SetBackgroundLowerLcdRequested(bool enabled);
    }
}
