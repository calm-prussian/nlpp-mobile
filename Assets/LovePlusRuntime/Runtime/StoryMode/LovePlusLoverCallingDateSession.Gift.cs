using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCallingDateSession
    {
        public IReadOnlyList<int> GiftCandidates()
            => LovePlusLoverGiftSession.GiftCandidates(Progression.LoverMode.Inventory);

        //3f0ca4 constructs task7d with the same owned status1..5 bank as
        //ordinary968, but does not create a DatePlay or consume ability grades.
        public void ConfigureGiftSelection(NativeCommandRegistry commands, Func<LovePlusLoverCallingDateSession, ScenarioCommandResult> show,
            Func<LovePlusLoverCallingDateSession, ScenarioCommandResult> showRegistered = null)
        {
            if (commands == null || show == null) throw new ArgumentNullException();
            commands.Register(968, c =>
            {
                if (disposed || returned || !ReferenceEquals(runtime, c.Runtime) ||
                    !ReferenceEquals(runtime.LoverScriptProcess, ScriptProcess))
                    throw new InvalidOperationException("Calling-date gift selection belongs to a retired Process.");
                return LovePlusLoverGiftSession.ExecuteSelection(c, Progression.LoverMode.Inventory,
                    ExecutionClock, () => show(this), showRegistered == null ? null : () => showRegistered(this));
            }, replace: true);
        }

        //Task7d callback writes globals, then the real t940 native1063 stores
        //the selected short. Cancellation leaves global0=513 and global1=1.
        public void SelectGift(int? item)
        {
            LovePlusLoverGiftSession.SelectGift(State, Progression.LoverMode.Inventory, item);
        }
    }
}
