using System;

namespace LovePlus.Scenario
{
    /// <summary>57893c's manager+6c/+68 tasks D3/D4. These are independent
    /// of D5/D6 and Renewal+7c. Empty slots have no retirement side effect.</summary>
    public sealed class LovePlusNaughtySkinshipTaskSlots
    {
        private IDisposable first, second;
        private bool retiring;
        internal bool Occupied => first != null || second != null;

        internal void RefreshLowerMotion(byte mode, int situation)
        {
            var task = mode == 1 ? first : mode == 2 ? second : null;
            (task as LovePlusSkinshipLowerMotion)?.Refresh(situation);
        }

        public void BindFirst(IDisposable task) => Bind(ref first, task);
        public void BindSecond(IDisposable task) => Bind(ref second, task);
        private static void Bind(ref IDisposable slot, IDisposable task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            if (slot != null) throw new InvalidOperationException("The original NaughtySkinship task slot is occupied.");
            slot = task;
        }
        public void Retire()
        {
            if (retiring) return;
            retiring = true;
            try
            {
                try { Release(ref first); }
                finally { Release(ref second); }
            }
            finally { retiring = false; }
        }

        private static void Release(ref IDisposable slot)
        {
            try { slot?.Dispose(); }
            finally { slot = null; }
        }
    }
}
