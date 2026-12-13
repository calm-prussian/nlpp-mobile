using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        private IReadOnlyList<int> extraTickets;
        public int? ExtraTicketIndex { get; private set; }
        // Native+84 owns date/cost rules. Outgoing6 can still copy slot0
        // when both records exist; do not infer its draft kind from the call type.
        public bool IsExtraDate => Appointments.DraftKind == 1;

        public IReadOnlyList<int> ExtraTickets
        {
            get
            {
                if (OutgoingType != 3) throw new InvalidOperationException("This invitation does not own selectSPDateItem.");
                if (extraTickets == null)
                {
                    extraTickets = ReadExtraTickets(Now.Month);
                }
                return extraTickets;
            }
        }

        private IReadOnlyList<int> ReadExtraTickets(int month)
        {
            var stock = new LovePlusLoverSharedStock(State, lover.Inventory);
            var mask = LovePlusLoverExtraDateRules.TicketMask(month, item => stock.IsOwned(2, item));
            return Array.AsReadOnly(Enumerable.Range(0, 30).Where(item => (mask & (1u << item)) != 0).ToArray());
        }

        private void PrepareExtraTicketSelector(ScenarioRuntime runtime)
        {
            LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var captured);
            var month = captured?.Month != null
                ? captured.Month() ?? throw new NotSupportedException("The extra-date selector has no captured Process month.")
                : (runtime.ScriptInputClock ?? Now).Month;
            if (LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out var inventory))
            {
                inventory.Validate?.Invoke();
                var category = inventory.ItemMasterPresent == false ? false : inventory.CategoryPresent?.Invoke(2);
                if (inventory.ItemMasterPresent == false || category == false)
                {
                    extraTickets = Array.Empty<int>();
                    return;
                }
                if (inventory.ItemMasterPresent != true || category == null)
                    throw new NotSupportedException("The extra-date selector requires its actual ticket category.");
            }
            extraTickets = ReadExtraTickets(month);
        }

        private void RestoreExtraTicketFromDraft()
        {
            var matches = Enumerable.Range(0, 30).Where(ticket => LovePlusLoverExtraDateRules.Spot(ticket) == Appointments.Draft.Spot).ToArray();
            if (matches.Length != 1) throw new NotSupportedException("The saved extra-date appointment has no unique original ticket mapping.");
            ExtraTicketIndex = matches[0];
        }

        public void SelectExtraTicket(int ticket)
        {
            if (!ExtraTickets.Contains(ticket)) throw new InvalidOperationException("This ticket is not in the original frozen selection list.");
            Appointments.SelectSpot(LovePlusLoverExtraDateRules.Spot(ticket));
            ExtraTicketIndex = ticket;
            PlaceAccepted = false; //5d3200 ->5d3f5c: kind1 has no ordinary place band.
            State.WriteGlobal(1, 0);
        }
    }
}
