using System;

namespace LovePlus.Scenario
{
    /// <summary>Initial Calendar3 child of one live scheduled ScriptProcess.
    /// Borrows that checkpoint's appointment/relationship/RNG owners. It is not
    /// a telephone transaction and does not publish or save the parent.</summary>
    public sealed class LovePlusLoverScheduledTravelInvitation : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverCalendar calendar;
        private readonly LovePlusLoverScriptProcessState process;
        private ScenarioRuntime runtime;
        private bool disposed, prepared;
        private bool? cancelled;
        private Action<DateTime> publishDate;
        public DateTime Clock { get; }
        public ScenarioAsyncTicket PendingTicket { get; private set; }
        public bool MeetingAccepted { get; private set; }
        public LovePlusLoverAppointmentState Appointments => lover.Appointments;

        public LovePlusLoverScheduledTravelInvitation(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime clock, LovePlusLoverCalendar calendar, LovePlusLoverScriptProcessState process)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            this.process = process ?? throw new ArgumentNullException(nameof(process));
            if (!lover.IsActive || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                lover.Appointments == null || process.Replay != 0)
                throw new InvalidOperationException("Initial travel selection needs its live scheduled owners.");
            Clock = clock;
        }

        public bool Owns(ScenarioRuntime value) => !disposed && runtime != null && ReferenceEquals(runtime, value) &&
            ReferenceEquals(runtime.GameState, state) && ReferenceEquals(runtime.LoverScriptProcess, process);

        private void RequireOwner()
        {
            if (!Owns(runtime)) throw new InvalidOperationException("Travel Calendar belongs to an inactive scheduled Process.");
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime value,
            Action<ScenarioAsyncTicket> showCalendar, Action<DateTime> publishAppointmentDate)
        {
            if (disposed || runtime != null || commands == null || value == null || showCalendar == null ||
                publishAppointmentDate == null || !ReferenceEquals(value.GameState, state) ||
                !ReferenceEquals(value.LoverScriptProcess, process))
                throw new InvalidOperationException("Bind the initial Calendar once to its actual scheduled VM.");
            runtime = value; publishDate = publishAppointmentDate;
            LovePlusTravelAppointmentCommands.Configure(commands, runtime, Appointments, process.Replay, context =>
            {
                RequireOwner();
                if (!ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("Scheduled travel appointment belongs to another VM.");
            });
            commands.Register(122, context =>
            {
                RequireOwner();
                if (!ReferenceEquals(context.Runtime, runtime) || context.Arguments.Count != 1 ||
                    unchecked((sbyte)context.RequireLastArgument()) != 3)
                    throw new NotSupportedException("Scheduled Calendar currently requires the original initial selector3.");
                if (PendingTicket != null) throw new InvalidOperationException("The scheduled Calendar child already exists.");
                //3f0aa4 ->5d3064/5d4c98(3,0). No saved-slot copy and no
                //girl-initiated flag, even when the dialogue is her invitation.
                Appointments.ResetDraft();
                Appointments.BeginDraft(3);
                MeetingAccepted = LovePlusLoverAppointmentRules.CheckMeeting(3, false,
                    LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value),
                    n => (int)state.NextRandom((uint)n));
                prepared = true; cancelled = null;
                PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 122, "Scheduled initial travel Calendar");
                showCalendar(PendingTicket);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(119, context =>
            {
                RequireOwner();
                if (!ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("Scheduled appointment commit belongs to another VM.");
                Appointments.CommitDraft(context.Arguments.Count != 0 && context.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }

        public byte BandsFor(DateTime date)
        {
            RequireOwner();
            if (!prepared) throw new InvalidOperationException("Prepare Calendar3 before reading its dates.");
            return calendar.TravelPermittedBands(Clock, date);
        }

        public void SelectDate(DateTime date)
        {
            RequireSelection();
            var bands = BandsFor(date);
            if (bands == 0 || !LovePlusLoverAppointmentRules.CheckDate(3, bands, date.Date,
                Appointments.Record(3), Appointments.Draft.Status, false, true, lover.GirlId,
                LovePlusLoverTelephoneRules.FeelingTier(lover.CharacterType.Value, lover.Feeling.Value), false,
                n => (int)state.NextRandom((uint)n)))
                throw new InvalidOperationException("The date is unavailable to the original travel Calendar.");
            Appointments.SelectDate(date.Date.AddHours(8));
            cancelled = false;
        }

        public void CancelSelection() { RequireSelection(); cancelled = true; }
        private void RequireSelection()
        {
            RequireOwner();
            if (PendingTicket == null || cancelled.HasValue)
                throw new InvalidOperationException("The scheduled Calendar no longer accepts input.");
        }

        //3ec80c: absent child completes; state!=3 remains busy. Only the
        //completion poll writes global1, retires the child and publishes month/
        //day from the actual draft (also the reset1900 date on cancellation).
        public bool PollPending()
        {
            RequireOwner();
            if (PendingTicket == null) return false;
            if (!cancelled.HasValue) return true;
            if (!Appointments.Draft.TryReadNativeDate(out var date))
                throw new NotSupportedException("The completed travel Calendar has no original draft date.");
            state.WriteGlobal(1, cancelled.Value ? 1u : 0u);
            PendingTicket = null;
            publishDate(date);
            return false;
        }

        public void Dispose() { disposed = true; PendingTicket = null; runtime = null; publishDate = null; }
    }
}
