using System;

namespace LovePlus.Scenario
{
    /// <summary>Original562: one argument selects a transient KVS request;
    /// other arities retain selection. Only a registered dirty key waits.</summary>
    public sealed class LovePlusProcessKvsWait : IDisposable
    {
        private readonly Func<uint, bool> pending;
        private readonly LovePlusProcessKvs processKvs;
        private Func<LovePlusProcessKvsWait, ScenarioAsyncTicket> createRegisteredWait;
        private uint selector;
        private bool selected, disposed;
        public ScenarioAsyncTicket Ticket { get; private set; }
        public uint ResumeValue { get; private set; }
        public LovePlusProcessKvsWait(Func<uint, bool> pending) => this.pending = pending ?? throw new ArgumentNullException(nameof(pending));
        public LovePlusProcessKvsWait(LovePlusProcessKvs processKvs) =>
            this.processKvs = processKvs ?? throw new ArgumentNullException(nameof(processKvs));
        public bool IsPending => !disposed && (processKvs != null
            ? processKvs.IsSelectedRequestPending : selected && pending(selector));

        public void BindRegisteredWait(Func<LovePlusProcessKvsWait, ScenarioAsyncTicket> createWait) =>
            createRegisteredWait = createWait ?? throw new ArgumentNullException(nameof(createWait));

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            void Validate(NativeCommandContext c)
            {
                if (runtime != null && !ReferenceEquals(runtime, c.Runtime))
                    throw new InvalidOperationException("KVS wait command belongs to a different scene VM.");
                if (processKvs != null && !ReferenceEquals(LovePlusProcessKvsCommands.ForProcess(c.Runtime), processKvs))
                    throw new InvalidOperationException("KVS wait command belongs to a retired process table.");
            }
            commands.Register(562, c => { Validate(c); return Execute(c); }, replace: true);
            if (processKvs != null)
            {
                commands.Register(563, c =>
                {
                    if (disposed) throw new ObjectDisposedException(nameof(LovePlusProcessKvsWait));
                    Validate(c);
                    return LovePlusProcessKvsCommands.ExecuteGet(c);
                }, replace: true);
                return;
            }
            //562 also publishes its selected hash under the process-local
            //9b758429 key. Preserve existing563 handling for every other key.
            if (commands.TryGetHandler(563, out var previousGet))
                commands.Register(563, c =>
                {
                    if (disposed) throw new ObjectDisposedException(nameof(LovePlusProcessKvsWait));
                    return c.Arguments.Count == 1 && c.RequireLastArgument() == 0x9b758429 && selected
                        ? ScenarioCommandResult.Completed(selector) : previousGet(c);
                }, replace: true);
        }
        public ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusProcessKvsWait));
            ResumeValue = (uint)c.Arguments.Count;
            if (c.Arguments.Count == 1)
            {
                selector = c.RequireLastArgument(); selected = true;
                processKvs?.SelectWaitKey(selector);
            }
            if (createRegisteredWait != null)
            {
                var resume = ResumeValue;
                c.CompleteAfterAsyncRegistration = () =>
                {
                    if (disposed) throw new ObjectDisposedException(nameof(LovePlusProcessKvsWait));
                    var ticket = createRegisteredWait(this);
                    return ticket == null ? ScenarioCommandResult.CompletedNativeWait(resume) :
                        ScenarioCommandResult.Suspended(ticket, resume, preserveNativeReturnValue: true);
                };
                return ScenarioCommandResult.Completed(resume);
            }
            if (!IsPending) return ScenarioCommandResult.Completed(ResumeValue);
            Ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "process-kvs-wait");
            return ScenarioCommandResult.Suspended(Ticket, ResumeValue, preserveNativeReturnValue: true);
        }
        public bool Advance()
        {
            if (disposed || Ticket == null || IsPending) return false;
            Ticket = null; return true;
        }
        public void Dispose() { disposed = true; Ticket = null; }
    }
}
