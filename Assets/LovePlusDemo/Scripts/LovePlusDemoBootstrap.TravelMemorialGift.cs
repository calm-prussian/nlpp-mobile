using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureTravelMemorialGiftSelection(NativeCommandRegistry commands,
            LovePlusLoverTravelSession owner, DateTime clock)
        {
            var runtime = scenarioDriver.Runtime;
            var inventory = owner.Progression.LoverMode.Inventory;
            bool Current() => ReferenceEquals(loverTravelSession, owner) && !owner.IsDisposed &&
                owner.HasActiveScript && ReferenceEquals(scenarioDriver?.Runtime, runtime);
            ScenarioCommandResult Show(bool registered) => registered
                ? OpenLoverGiftSelection(owner.State, inventory, Current, (current, submit) =>
                    ShowSharedGiftPanel(() => LovePlusLoverGiftSession.GiftCandidates(inventory), inventory,
                        submit, current, () => { }))
                : OpenLoverSelectionWait(968, false, "travel-memorial-gift", Current, (current, completed) =>
                    ShowSharedGiftPanel(() => LovePlusLoverGiftSession.GiftCandidates(inventory), inventory,
                        item => LovePlusLoverGiftSession.SelectGift(owner.State, inventory, item), current, completed));
            owner.ConfigureMemorialGiftSelection(commands, clock, () => Show(false), () => Show(true));
        }
    }
}
