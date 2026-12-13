using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// ScriptProcess+1e0 (35c934/35c7xx). Transient per-Process person-eye
    /// observation; native961 only reads Value. This is separate from both
    /// the saved relationship and the global Renewal eye-pattern owner.
    /// </summary>
    public sealed class LovePlusProcessPersonEyes
    {
        private readonly Func<long> monotonicNanoseconds;
        private readonly Func<short, DateTime, int?> resolveBaseline;
        private readonly Func<int?> readRenewalValue;
        private readonly ScenarioRandomStream random;

        public uint Value { get; private set; }
        public int Baseline { get; private set; }
        public int Window => 2;
        public int Offset { get; private set; }
        public uint Mode { get; private set; } = 2;
        public short Background { get; private set; } = -1;
        public DateTime CapturedClock { get; private set; }
        public long LastScheduledNanoseconds { get; private set; }
        public long IntervalNanoseconds { get; private set; }

        public LovePlusProcessPersonEyes(Func<DateTime> hardwareClock,
            Func<long> monotonicNanoseconds, Func<short, DateTime, int?> resolveBaseline,
            Func<int?> readRenewalValue)
        {
            if (hardwareClock == null) throw new ArgumentNullException(nameof(hardwareClock));
            this.monotonicNanoseconds = monotonicNanoseconds ?? throw new ArgumentNullException(nameof(monotonicNanoseconds));
            this.resolveBaseline = resolveBaseline ?? throw new ArgumentNullException(nameof(resolveBaseline));
            this.readRenewalValue = readRenewalValue ?? throw new ArgumentNullException(nameof(readRenewalValue));
            //35c934 captures RTC, then6ebdb8 reads RTC again for its private
            //RNG seed. Preserve the two observations even across a clock edge.
            CapturedClock = Milliseconds(hardwareClock());
            random = ScenarioRandomStream.FromLocalClock(hardwareClock());
            Recalculate();
            Schedule();
        }

        public LovePlusProcessPersonEyes(DateTime hardwareClock,
            Func<long> monotonicNanoseconds, Func<short, DateTime, int?> resolveBaseline,
            Func<int?> readRenewalValue)
            : this(() => hardwareClock, monotonicNanoseconds, resolveBaseline, readRenewalValue) { }

        //35c75c: invalid full unsigned modes select2. Changing mode alone
        //does not reset the value, consume RNG or reschedule the deadline.
        public void SetMode(uint mode) => Mode = mode <= 3 ? mode : 2;

        //35c638: successful state2 token resolution resets these core fields,
        //while retaining the allocated RNG, captured clock and timer. This
        //is a separate lifecycle operation from the constructor/replay mode.
        public void ResetCore()
        {
            Value = 2;
            Baseline = 2;
            Offset = 0;
            Mode = 2;
            Background = -1;
        }

        //35c76c: an actual background/date publication always recomputes,
        //even when the background ID is unchanged.
        public void BindBackground(short background, DateTime capturedProcessClock)
        {
            Background = background;
            CapturedClock = Milliseconds(capturedProcessClock);
            Recalculate();
            Schedule();
        }

        //35c904 compares sign-extended stored S16 against the complete I32
        //argument before truncating the new ID. 65535 therefore differs from
        //stored -1 and does reset it, while -1 itself does not.
        public void SetBackground(int background)
        {
            if (Background == background) return;
            Background = unchecked((short)background);
            Recalculate();
            Schedule();
        }

        //35c89c falls through into35c8a4, with no35c684 timer reset.
        public void SetOffset(int offset)
        {
            Offset = offset;
            Recalculate();
        }

        private void Recalculate()
        {
            var environment = Background == -1 ? 0 : resolveBaseline(Background, CapturedClock);
            if (!environment.HasValue) return;
            Baseline = Math.Max(0, Math.Min(4, unchecked(environment.Value + Offset)));
            Value = (uint)Baseline;
        }

        /// <summary>
        /// 35c794, called only by the real host's admitted Process tick.
        /// Null from readRenewalValue means observed global owner absence;
        /// missing observation must be rejected by that input, not guessed.
        /// </summary>
        public void Tick()
        {
            if (Mode == 0) return;
            var renewal = readRenewalValue();
            if (renewal.HasValue)
            {
                Value = unchecked((uint)renewal.Value);
                return;
            }
            //Original signed64 subtraction/comparison, including clock
            //rollback and wrap. Equality never advances; no catch-up loop.
            var elapsed = unchecked(monotonicNanoseconds() - LastScheduledNanoseconds);
            if (elapsed <= IntervalNanoseconds) return;
            var current = unchecked((int)Value);
            int next;
            if (current > 3) next = 3;
            else if (current < 1) next = 1;
            else if (current >= unchecked(Baseline + Window)) next = current - 1;
            else if (current <= unchecked(Baseline - Window)) next = current + 1;
            else
            {
                var roll = Next(100);
                var down = current > Baseline ? roll >= 30 : current < Baseline ? roll < 30 : roll < 50;
                next = current + (down ? -1 : 1);
            }
            Value = unchecked((byte)next);
            Schedule();
        }

        private void Schedule()
        {
            uint milliseconds;
            switch (Mode)
            {
                case 0: milliseconds = uint.MaxValue; break;
                case 1: milliseconds = Next(61) * 100 + 4000; break;
                case 3: milliseconds = Next(26) * 100 + 500; break;
                default: milliseconds = Next(31) * 100 + 2000; break;
            }
            IntervalNanoseconds = (long)milliseconds * 1000000;
            //The reschedule observes the platform clock a second time after
            //Tick's elapsed test, matching35c684's separate service call.
            LastScheduledNanoseconds = monotonicNanoseconds();
        }

        private uint Next(uint bound)
        {
            //6ebcb4 uses this owner's71d21c stream, never shared Process RNG.
            var words = random.StateWords;
            var first = words[0];
            var last = words[3];
            var mixed = unchecked(first ^ first << 11);
            var result = unchecked(mixed ^ mixed >> 8 ^ last ^ last >> 19);
            words[0] = words[1]; words[1] = words[2]; words[2] = last; words[3] = result;
            return result % bound;
        }

        public uint[] CaptureRandomState() => (uint[])random.StateWords.Clone();

        private static DateTime Milliseconds(DateTime value) =>
            value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
