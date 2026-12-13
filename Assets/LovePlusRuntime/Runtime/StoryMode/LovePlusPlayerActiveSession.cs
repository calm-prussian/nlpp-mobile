using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Consumption/recovery of the shared Active balance, with
    /// script-boundary publication. Native100 belongs to Player personality
    /// axes and must never be installed by this balance transaction.</summary>
    public sealed class LovePlusPlayerActiveSession
    {
        private readonly LovePlusProgressionState progression;
        private readonly string baseline;
        public LovePlusPlayerActiveState State { get; }
        public bool IsCommitted { get; private set; }

        public LovePlusPlayerActiveSession(LovePlusProgressionState progression)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            if (progression.PlayerActive == null)
                throw new NotSupportedException("The saved player Active owner is unavailable.");
            baseline = JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot());
            State = progression.PlayerActive.Copy();
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            //Kept as the existing transaction setup boundary for callers.
            //The actual personality command is bound separately to Player+38.

        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted) throw new InvalidOperationException("Active result was already committed.");
            if (runtime?.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed script can commit Active changes.");
            if (JsonConvert.SerializeObject(progression.PlayerActive?.CaptureSnapshot()) != baseline)
                throw new InvalidOperationException("Player Active changed during the script.");
            progression.CommitPlayerActive(State);
            IsCommitted = true;
        }
    }
}
