using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed class LovePlusLoverShopTransaction
    {
        private readonly ScenarioGameState liveState;
        private readonly LovePlusLoverItemInventory liveInventory;
        private readonly LovePlusLoverWallet liveWallet;
        private readonly string baselineState;
        private readonly string baselineInventory;
        private readonly string baselineWallet;
        public ScenarioGameState State { get; }
        public LovePlusLoverItemInventory Inventory { get; }
        public LovePlusLoverWallet Wallet { get; }
        public bool IsCommitted { get; private set; }
        public LovePlusLoverShopTransaction(ScenarioGameState state, LovePlusLoverItemInventory inventory, LovePlusLoverWallet wallet)
        {
            liveState = state ?? throw new ArgumentNullException(nameof(state));
            liveInventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            liveWallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            inventory.ValidateSavedShape(); wallet.Validate();
            baselineState = JsonConvert.SerializeObject(state.CaptureSnapshot());
            baselineInventory = JsonConvert.SerializeObject(inventory);
            baselineWallet = JsonConvert.SerializeObject(wallet);
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Inventory = inventory.Copy(); Wallet = wallet.Copy();
        }
        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted) throw new InvalidOperationException("Shop transaction already committed.");
            if (runtime == null || !ReferenceEquals(runtime.GameState, State) || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed original shop script may commit.");
            Inventory.ValidateSavedShape(); Wallet.Validate();
            if (JsonConvert.SerializeObject(liveState.CaptureSnapshot()) != baselineState ||
                JsonConvert.SerializeObject(liveInventory) != baselineInventory ||
                JsonConvert.SerializeObject(liveWallet) != baselineWallet)
                throw new InvalidOperationException("Live state changed while shopping; purchase was not committed.");
            liveState.RestoreSnapshot(State.CaptureSnapshot());
            liveInventory.mediaOwned = Inventory.mediaOwned == null ? null : (bool[])Inventory.mediaOwned.Clone();
            Inventory.CopyPrimaryRecordsTo(liveInventory);
            liveInventory.selected2 = Inventory.selected2; liveInventory.selected3 = Inventory.selected3;
            liveInventory.selected5 = Inventory.selected5; liveInventory.selected7 = Inventory.selected7;
            liveWallet.balance = Wallet.balance; liveWallet.previousBalance = Wallet.previousBalance;
            liveWallet.maximumBalance = Wallet.maximumBalance; liveWallet.earned = Wallet.earned;
            IsCommitted = true;
        }
    }
}
