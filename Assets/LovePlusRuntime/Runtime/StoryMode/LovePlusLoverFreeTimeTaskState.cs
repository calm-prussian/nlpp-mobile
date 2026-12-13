using System;

namespace LovePlus.Scenario
{
    /// <summary>Transient Process+128 task. No player/save keys. State1/2 has
    /// no restored natural producer; ACK preserves the observed byte.</summary>
    public sealed class LovePlusLoverFreeTimeTaskState
    {
        public LovePlusLoverFreeTimeRequest Request { get; }
        public byte State { get; private set; } //+73
        public byte Mode => Request?.Mode ?? 0;
        public byte EndType { get; private set; } //+74
        public byte ReadyByte { get; private set; } //+89
        public byte AcknowledgementByte { get; private set; } //+8a
        public byte AcknowledgementPolledByte { get; private set; } //+8b
        public byte EndingByte { get; private set; } //+8c
        public bool CompletionReady => ReadyByte != 0;
        public bool AcknowledgementRequested => AcknowledgementByte != 0;
        public bool AcknowledgementObserved => AcknowledgementPolledByte != 0;
        public bool EndRequested => EndingByte != 0;
        public bool IsRetired { get; private set; }
        internal bool CanBeginClose => EndRequested && AcknowledgementByte == AcknowledgementPolledByte;

        internal LovePlusLoverFreeTimeTaskState(LovePlusLoverFreeTimeRequest request = null) { Request = request; }

        internal void Acknowledge() //3b5940/5954, identical; no UI/State/result change.
        {
            RequireCurrent();
            ReadyByte = 0;
            AcknowledgementByte = 1;
        }

        internal bool PollBusy() //3b5bd4, inverted by3ec80c for registered526.
        {
            RequireCurrent();
            var busy = !CompletionReady;
            if (busy && AcknowledgementRequested) AcknowledgementPolledByte = 1;
            return busy;
        }

        internal void RequestEnd(byte result)
        { RequireCurrent(); EndType = result; EndingByte = 1; }

        internal void BeginClose() //3b5990 phase6/step1.
        {
            RequireCurrent();
            if (!CanBeginClose) throw new InvalidOperationException("Free-time close has an unobserved acknowledgement.");
            State = 0;
        }

        internal void CompleteClose() //3b5990 phase6/step6 also republishes on later updates.
        { RequireCurrent(); ReadyByte = 1; }

        internal void ClearEndRequest() //3b5984, before native531 releases the task.
        { RequireCurrent(); EndingByte = 0; }

        internal void Retire() { IsRetired = true; }
        private void RequireCurrent()
        { if (IsRetired) throw new ObjectDisposedException(nameof(LovePlusLoverFreeTimeTaskState)); }
    }
}
