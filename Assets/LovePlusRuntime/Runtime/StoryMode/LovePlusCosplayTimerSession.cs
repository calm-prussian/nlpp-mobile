using System;

namespace LovePlus.Scenario
{
    /// <summary>Original CosplayTimer1dcf84/1dcfb8; ScriptProcess+15c.
    /// Only the host's monotonic clock and explicit skip input are platform inputs.</summary>
    public sealed class LovePlusCosplayTimerSession : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly Func<ulong> clock;
        private Func<LovePlusCosplayTimerSession, ScenarioAsyncTicket> createRegisteredWait;
        private IScenarioScreenSink skipIconScreen;
        private ulong previous;
        private bool skip, disposed;
        public bool IsActive { get; private set; }
        public float Remaining { get; private set; } = 3000;
        public float Elapsed { get; private set; }
        public byte Reaction { get; private set; }
        public bool Waiting { get; private set; } = true;
        public bool SkipIconEnabled { get; private set; }
        public ScenarioAsyncTicket PendingTicket { get; private set; }
        public uint ResumeValue { get; private set; }

        public LovePlusCosplayTimerSession(ScenarioGameState state, Func<ulong> clock)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); this.clock = clock ?? throw new ArgumentNullException(nameof(clock)); }

        public void Start()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusCosplayTimerSession));
            if (IsActive) return;
            IsActive = true; Remaining = 3000; Elapsed = 0; Reaction = 0; Waiting = true; previous = clock();
            new LovePlusLoverStatisticsState(state).RecordCostumeView();
        }
        public void RequestSkip() { if (IsActive && SkipIconEnabled) skip = true; }

        public void BindSkipIcon(IScenarioScreenSink screen) => skipIconScreen = screen;

        internal static ScenarioCommandResult SetSkipIcon(NativeCommandContext command, IScenarioScreenSink screen)
        {
            var count = (uint)command.Arguments.Count;
            if (count != 0)
            {
                if (command.RequireLastArgument() != 0) screen?.PushSubMenu(13);
                else screen?.PopSubMenu();
            }
            return ScenarioCommandResult.Completed(count);
        }
        public bool Advance()
        {
            if (!IsActive) return false;
            var now = clock();
            var milliseconds = unchecked((long)(now - previous)) / 1000000;
            previous = now;
            Step(state, Remaining, Elapsed, Reaction, milliseconds, skip,
                out var remaining, out var elapsed, out var reaction, out var waiting);
            skip = false; Remaining = remaining; Elapsed = elapsed; Reaction = reaction; Waiting = waiting;
            if (PendingTicket == null || Waiting) return false;
            PendingTicket = null; return true;
        }
        public static void Step(ScenarioGameState state, float remaining, float elapsed, byte reaction,
            long milliseconds, bool skip, out float nextRemaining, out float nextElapsed, out byte nextReaction, out bool waiting)
        {
            if (skip) { elapsed = 180000; remaining = 0; }
            var delta = (float)milliseconds;
            nextRemaining = remaining - delta; nextElapsed = elapsed + delta; nextReaction = reaction;
            waiting = nextRemaining >= 0;
            if (waiting) return;
            nextRemaining = (state.NextRandom(5000) + 15000) & 65535;
            if (nextElapsed > 180000) { nextReaction = 21; return; }
            var count = nextElapsed <= 120000 ? 5u : 10u;
            var offset = nextElapsed <= 60000 ? 0 : nextElapsed <= 120000 ? 5 : 10;
            do
            {
                var value = state.NextRandom(count);
                nextReaction = (byte)(offset + (value == 0 ? count : value));
            } while (nextReaction == reaction);
        }
        public byte ReadReaction()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusCosplayTimerSession));
            var value = IsActive ? Reaction : (byte)21;
            if (value == 21)
            {
                IsActive = false;
                PendingTicket = null;
                skip = false;
            }
            return value;
        }

        internal static ScenarioCommandResult ReadAbsentTimer(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(LovePlusScriptProcessCommands.GetProcess(context.Runtime) != null
                ? 21u : (uint)context.Arguments.Count);
        public void Dispose()
        { disposed = true; IsActive = false; PendingTicket = null; SkipIconEnabled = false; skip = false; }

        public void BindRegisteredWait(Func<LovePlusCosplayTimerSession, ScenarioAsyncTicket> createWait) =>
            createRegisteredWait = createWait ?? throw new ArgumentNullException(nameof(createWait));

        public void Configure(NativeCommandRegistry commands, Action<NativeCommandContext> validate = null)
        {
            commands.Register(364, c =>
            {
                validate?.Invoke(c);
                Start();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(369, c =>
            {
                validate?.Invoke(c);
                if (disposed) throw new ObjectDisposedException(nameof(LovePlusCosplayTimerSession));
                var arity = (uint)c.Arguments.Count;
                if (createRegisteredWait != null)
                {
                    c.CompleteAfterAsyncRegistration = () =>
                    {
                        var ticket = createRegisteredWait(this);
                        return ticket == null ? ScenarioCommandResult.CompletedNativeWait(arity) :
                            ScenarioCommandResult.Suspended(ticket, arity, preserveNativeReturnValue: true);
                    };
                    return ScenarioCommandResult.Completed(arity);
                }
                ResumeValue = arity;
                if (!IsActive || !Waiting) return ScenarioCommandResult.Completed(ResumeValue);
                PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "cosplay-timer");
                return ScenarioCommandResult.Suspended(PendingTicket, ResumeValue, preserveNativeReturnValue: true);
            }, replace: true);
            commands.Register(370, c =>
            {
                validate?.Invoke(c);
                return ScenarioCommandResult.Completed(ReadReaction());
            }, replace: true);
            //The host renders this shared script control and routes an actual click to RequestSkip.
            commands.Register(390, c =>
            {
                validate?.Invoke(c);
                var result = SetSkipIcon(c, skipIconScreen);
                if (c.Arguments.Count > 0) SkipIconEnabled = c.RequireLastArgument() != 0;
                return result;
            }, replace: true);
        }
    }
}
