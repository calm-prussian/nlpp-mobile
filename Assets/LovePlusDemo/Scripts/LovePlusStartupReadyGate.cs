using System;

namespace LovePlus.Demo
{
    // Copyright timing and resource readiness have independent owners. Neither
    // completion may start gameplay alone, and scene teardown cancels late work.
    public sealed class LovePlusStartupReadyGate : IDisposable
    {
        private Action ready;
        private bool copyrightFinished;
        private bool contentReady;

        public LovePlusStartupReadyGate(Action ready)
        {
            this.ready = ready ?? throw new ArgumentNullException(nameof(ready));
        }

        public void FinishCopyright()
        {
            copyrightFinished = true;
            TryStart();
        }

        public void FinishContent()
        {
            contentReady = true;
            TryStart();
        }

        private void TryStart()
        {
            if (!copyrightFinished || !contentReady || ready == null) return;
            var callback = ready;
            ready = null;
            callback();
        }

        public void Dispose() => ready = null;
    }
}
