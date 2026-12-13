using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        private uint? presentationSelector;
        private uint selectorPreviousGlobal, selectorCompletedGlobal;
        private bool selectorInputReady;
        private int? pendingExtraTicket;

        public bool HasOpenSelectorPresentation(uint id) => presentationSelector == id;

        public void BeginSelectorPresentation(uint id, ScenarioRuntime runtime)
        {
            ValidateSelectorPresentation(runtime);
            if (id is not (122 or 124 or 125 or 126 or 898)) throw new ArgumentOutOfRangeException(nameof(id));
            if (presentationSelector.HasValue)
                throw new InvalidOperationException("The prior appointment selector has not retired.");
            presentationSelector = id;
            selectorPreviousGlobal = State.ReadGlobal(1);
            pendingExtraTicket = null;
            selectorInputReady = false;
        }

        public void SubmitExtraTicket(int? ticket, ScenarioRuntime runtime)
        {
            ValidateSelectorPresentation(runtime);
            if (presentationSelector != 898 || selectorInputReady)
                throw new InvalidOperationException("The extra-date selector no longer accepts input.");
            if (ticket.HasValue && !ExtraTickets.Contains(ticket.Value))
                throw new InvalidOperationException("The selected ticket is outside the current menu.");
            pendingExtraTicket = ticket;
            selectorInputReady = true;
        }

        public void CompleteSelectorPresentation(uint id, ScenarioRuntime runtime)
        {
            ValidateSelectorPresentation(runtime);
            if (id == 898 || presentationSelector != id || selectorInputReady)
                throw new InvalidOperationException("This appointment selector no longer accepts input.");
            //The original task has updated its draft, but3ec80c owns the VM
            //result and text publication. A UI click is not that completion poll.
            selectorCompletedGlobal = State.ReadGlobal(1);
            if (id != 125) State.WriteGlobal(1, selectorPreviousGlobal);
            selectorInputReady = true;
        }

        public bool PollSelectorPresentation(uint id, ScenarioRuntime runtime)
        {
            ValidateSelectorPresentation(runtime);
            if (presentationSelector != id || !selectorInputReady) return false;
            if (id == 898)
            {
                if (pendingExtraTicket.HasValue) SelectExtraTicket(pendingExtraTicket.Value);
                else CancelSelection();
                pendingExtraTicket = null;
            }
            else if (id != 125) State.WriteGlobal(1, selectorCompletedGlobal);
            if (id is 124 or 125)
            {
                var map = id == 125 || selectorCompletedGlobal == 0 ? Appointments.Draft.Spot : (short)-1;
                var process = LovePlusScriptProcessCommands.GetProcess(runtime);
                if (process == null) runtime.SelectedScriptMap = map;
                else process.SelectedScriptMap = map;
            }
            presentationSelector = null;
            selectorInputReady = false;
            return true;
        }

        private void ValidateSelectorPresentation(ScenarioRuntime runtime)
        {
            if (runtime == null || IsCommitted || !ReferenceEquals(runtime, appointmentRuntime))
                throw new InvalidOperationException("The appointment selector belongs to its original active VM.");
            LovePlusTelephoneAppointmentCommands.ValidateBound(runtime);
        }
    }
}
