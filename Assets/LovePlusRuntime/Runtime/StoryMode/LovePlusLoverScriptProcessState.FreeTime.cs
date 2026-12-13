using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScriptProcessState
    {
        public LovePlusLoverFreeTimeTaskState CurrentFreeTimeTask { get; private set; }
        private LovePlusLoverFreeTimeSession freeTimePresentation;
        internal LovePlusLoverFreeTimeSession FreeTimePresentation => freeTimePresentation;

        internal void BindFreeTimePresentation(LovePlusLoverFreeTimeSession session)
        {
            if (freeTimePresentation != null && !ReferenceEquals(freeTimePresentation, session))
                throw new InvalidOperationException("The Process already has another free-time presentation owner.");
            freeTimePresentation = session;
        }
        internal void UnbindFreeTimePresentation(LovePlusLoverFreeTimeSession session)
        { if (ReferenceEquals(freeTimePresentation, session)) freeTimePresentation = null; }

        internal LovePlusLoverFreeTimeTaskState GetOrCreateFreeTimeTask()
        {
            if (CurrentFreeTimeTask == null) InstallFreeTimeTask(new LovePlusLoverFreeTimeTaskState());
            return CurrentFreeTimeTask;
        }
        internal void InstallFreeTimeTask(LovePlusLoverFreeTimeTaskState task)
        {
            if (CurrentFreeTimeTask != null || task == null || task.IsRetired)
                throw new InvalidOperationException("Free-time task replacement must retire the previous task first.");
            CurrentFreeTimeTask = task;
            freeTimePresentation?.ObserveTask(task);
        }
        internal void ReleaseFreeTimeTask()
        {
            CurrentFreeTimeTask?.Retire();
            CurrentFreeTimeTask = null;
            freeTimePresentation?.ObserveTask(null);
        }
    }
}
