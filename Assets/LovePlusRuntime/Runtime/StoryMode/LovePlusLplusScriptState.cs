using System;

namespace LovePlus.Scenario
{
    /// <summary>Transient task6c state shared by its nested script VMs.
    /// Selector token/minutes come from1f201c; the shared start clock is the
    /// real1f1628/1fbc88 publication, not the frozen Process script clock.</summary>
    public sealed partial class LovePlusLplusScriptState : IDisposable
    {
        private static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        private readonly Func<DateTime> clock;
        private readonly Func<DateTime?> segmentStart;
        private readonly LovePlusPlayerProfile profile;
        private ulong scriptToken;
        private byte segmentMinutes;
        private byte? fashionShowMode;
        private bool disposed;
        public LovePlusLplusStatusState Status { get; } = new LovePlusLplusStatusState();

        public LovePlusLplusScriptState(Func<DateTime> clock, Func<DateTime?> segmentStart,
            LovePlusPlayerProfile profile = null)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.segmentStart = segmentStart ?? throw new ArgumentNullException(nameof(segmentStart));
            this.profile = profile;
        }

        public void SelectObject(ulong token, byte minutes)
        { RequireActive(); scriptToken = token; segmentMinutes = minutes; }

        public bool SegmentEnded()
        {
            RequireActive();
            //Fresh shared1faa00 clears+40/+44 to native ms0. The portable
            //LastObjectTime null is that explicit fresh sentinel, not "now".
            var start = segmentStart() ?? Epoch;
            var delta = unchecked(NativeMilliseconds(clock()) - NativeMilliseconds(start));
            var elapsed = unchecked(delta * 1000000L);
            var target = scriptToken == 0 ? 0L : segmentMinutes * 60000000000L;
            return elapsed >= target;
        }

        public uint FashionShowMode
        {
            get
            {
                RequireActive();
                return fashionShowMode ?? throw new NotSupportedException("L+ fashion-show mode has no observed native482 producer.");
            }
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Action<NativeCommandContext> validate)
        {
            if (commands == null || runtime == null || validate == null) throw new ArgumentNullException();
            //The task's clock is the live device RTC (also used by its polling),
            //not Current.Clock/Playback.ScriptClock captured for this script.
            runtime.RealTimeClock = clock;
            void Guard(NativeCommandContext command)
            {
                RequireActive();
                if (!ReferenceEquals(command.Runtime, runtime))
                    throw new InvalidOperationException("L+ script state belongs to another VM.");
                validate(command);
            }
            commands.Register(477, command =>
            { Guard(command); return ScenarioCommandResult.Completed(SegmentEnded() ? 1u : 0u); }, replace: true);
            ConfigureAstrology(commands, Guard);
            commands.Register(482, command =>
            {
                Guard(command);
                fashionShowMode = command.Arguments.Count == 0 ? (byte)0 : unchecked((byte)command.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
            commands.Register(483, command =>
            { Guard(command); return ScenarioCommandResult.Completed(FashionShowMode); }, replace: true);
            commands.Register(484, command =>
            {
                Guard(command);
                Status.SetScriptSelector(command.Arguments.Count == 0 ? 0u : command.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
        }

        public static void ConfigureAbsent(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 477, 478, 479, 480, 482, 483, 484, 487 })
                commands.Register(native, command => ScenarioCommandResult.Completed((uint)command.Arguments.Count), replace: true);
        }

        private static long NativeMilliseconds(DateTime date) => (date.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;
        private void RequireActive() { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusScriptState)); }
        public void Dispose() => disposed = true;
    }
}
