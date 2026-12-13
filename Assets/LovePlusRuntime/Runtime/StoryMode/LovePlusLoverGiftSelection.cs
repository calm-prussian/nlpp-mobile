using System;

namespace LovePlus.Scenario
{
    /// <summary>Original ScriptProcess+148 selection child. Confirmation stores
    /// its result; a retained968 poll publishes the argument slots once.</summary>
    public sealed class LovePlusLoverGiftSelection : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverItemInventory inventory;
        private int? selectedItem;
        public bool Active { get; private set; } = true;
        public bool Ready { get; private set; }

        public LovePlusLoverGiftSelection(ScenarioGameState state, LovePlusLoverItemInventory inventory)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        }

        public bool Submit(int? item)
        {
            if (!Active || Ready) return false;
            LovePlusLoverGiftSession.ValidateGiftSelection(inventory, item);
            selectedItem = item;
            Ready = true;
            return true;
        }

        public bool Poll()
        {
            if (!Active) return true;
            if (!Ready) return false;
            LovePlusLoverGiftSession.PublishGiftSelection(state, selectedItem);
            Retire();
            return true;
        }

        public void Retire()
        {
            Active = Ready = false;
            selectedItem = null;
        }

        public void Dispose() => Retire();
    }
}
