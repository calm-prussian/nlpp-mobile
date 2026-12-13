using System;

namespace LovePlus.Scenario
{
    /// <summary>Controller7's two actual3a97c8 observations. Diary header dates,
    /// observed clocks and list positions do not select the historical owner.</summary>
    public sealed class LovePlusLoverDeferredDiarySelection
    {
        public ushort SummaryIndex { get; }
        public DateTime SceneClock { get; }
        public DateTime CurrentSummaryClock { get; }
        public bool Historical => SceneClock.Date != CurrentSummaryClock.Date;

        private LovePlusLoverDeferredDiarySelection(ushort index, DateTime selected, DateTime current)
        { SummaryIndex = index; SceneClock = selected; CurrentSummaryClock = current; }

        public static LovePlusLoverDeferredDiarySelection Resolve(LovePlusLoverArchiveSummaryState.Entry selected,
            LovePlusLoverArchiveSummaryState.Snapshot currentManager, ushort index)
        {
            if (index >= LovePlusLoverArchiveSummaryState.Capacity)
                throw new ArgumentOutOfRangeException(nameof(index));
            if (selected?.used == null || selected.used == 0 || !selected.clock.HasValue)
                throw new NotSupportedException("The actual selected summary clock is unavailable.");
            if (currentManager?.entries?.Length != LovePlusLoverArchiveSummaryState.Capacity ||
                currentManager.entries[index]?.used == null)
                throw new NotSupportedException("The same-index current Diary summary owner is unavailable.");
            var current = currentManager.entries[index];
            //3a97c8 does not copy an unused row. Its real temporary retains
            //3a8cc8's known zero-date clock, independently of any stale fields.
            var currentClock = current.used == 0 ? 0ul : current.clock ??
                throw new NotSupportedException("The used current Diary summary clock is unavailable.");
            return new LovePlusLoverDeferredDiarySelection(index, Decode(selected.clock.Value), Decode(currentClock));
        }

        public LovePlusLoverDiaryDaySnapshot SelectDay(LovePlusLoverDiaryArchive diary)
        {
            if (diary == null) throw new ArgumentNullException(nameof(diary));
            return (Historical ? diary.FindArchivedDay(SceneClock) : diary.CaptureCurrentSnapshot()) ??
                throw new NotSupportedException("The selected deferred daily Diary owner is unavailable.");
        }

        private static DateTime Decode(ulong clock)
        {
            try { return new DateTime(2000, 1, 1).AddTicks(checked(unchecked((long)clock) * TimeSpan.TicksPerMillisecond)); }
            catch (Exception error) when (error is OverflowException || error is ArgumentOutOfRangeException)
            { throw new NotSupportedException("The original summary clock is outside the supported calendar range.", error); }
        }
    }
}
