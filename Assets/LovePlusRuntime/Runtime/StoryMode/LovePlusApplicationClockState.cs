using System;

namespace LovePlus.Scenario
{
    /// <summary>Application1618e4 +b8/+bc. This object belongs to the running
    /// application, not a save slot, and starts fresh only with the application.</summary>
    public sealed class LovePlusApplicationClockState
    {
        public bool FirstObservation { get; private set; } = true;
        public int? AbsentDays { get; private set; }
        public LovePlusApplicationClockState Copy() => new LovePlusApplicationClockState
        { FirstObservation = FirstObservation, AbsentDays = AbsentDays };
        public void Publish(LovePlusApplicationClockState staged)
        {
            if (staged == null) throw new ArgumentNullException(nameof(staged));
            FirstObservation = staged.FirstObservation; AbsentDays = staged.AbsentDays;
        }
        //4c3b84(startup=true) and4d0e50, before their respective daily update.
        public void ApplyPrelude(ScenarioGameState state, int days)
        {
            var first = FirstObservation;
            if (first) { FirstObservation = false; AbsentDays = Math.Max(0, days); }
            if (!AbsentDays.HasValue) throw new InvalidOperationException("Application absence has not been observed.");
            new LovePlusLoverStatisticsState(state).ApplyApplicationAbsence(AbsentDays.Value, first);
        }
        //4c4f74/4cf018 write16c880; day0 retains the previous app value.
        public void ObserveDailyUpdate(int days)
        {
            if (days == 0) return;
            AbsentDays = days > 1 ? days : 0;
        }
    }
}
