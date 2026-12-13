using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GiftSelectionBinding loverGiftSelection;

        private sealed class GiftSelectionBinding
        {
            public ScenarioRuntime Runtime;
            public ScenarioGameState State;
            public LovePlusLoverItemInventory Inventory;
            public LovePlusLoverGiftSelection Selection;
            public Func<bool> CurrentOwner;
            public LovePlusLoverDateSelectionPanel Panel;
            public bool Retired;
            public bool IsCurrent(ScenarioRuntime runtime) => !Retired && ReferenceEquals(Runtime, runtime) &&
                CurrentOwner() && Runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted);
            public void Retire()
            {
                if (Retired) return;
                Retired = true;
                Selection.Retire();
                Panel?.Dispose();
            }
        }

        private ScenarioCommandResult OpenLoverGiftSelection(ScenarioGameState state, LovePlusLoverItemInventory inventory,
            Func<bool> currentOwner, Action<Func<bool>, Action<int?>> show)
        {
            var runtime = scenarioDriver.Runtime;
            if (!ReferenceEquals(runtime.GameState, state)) throw new InvalidOperationException("Gift selection needs its actual VM state.");
            var binding = loverGiftSelection;
            if (binding != null && (!binding.IsCurrent(runtime) || !ReferenceEquals(binding.State, state) ||
                                    !ReferenceEquals(binding.Inventory, inventory) || !binding.Selection.Active))
            {
                RetireLoverGiftSelection();
                binding = null;
            }
            if (binding == null)
            {
                binding = new GiftSelectionBinding { Runtime = runtime, State = state, Inventory = inventory,
                    Selection = new LovePlusLoverGiftSelection(state, inventory), CurrentOwner = currentOwner };
                loverGiftSelection = binding;
                void RetireCurrent()
                {
                    if (ReferenceEquals(loverGiftSelection, binding)) RetireLoverGiftSelection();
                }
                runtime.ExecutionFinalizing += (_, _) => RetireCurrent();
                runtime.ExecutionFaulted += _ => RetireCurrent();
                bool Current() => ReferenceEquals(loverGiftSelection, binding) && binding.IsCurrent(scenarioDriver?.Runtime) &&
                    binding.Selection.Active;
                var previousPanel = loverDateSelection;
                show(Current, item => { if (Current()) binding.Selection.Submit(item); });
                if (!ReferenceEquals(previousPanel, loverDateSelection)) binding.Panel = loverDateSelection;
            }
            var ticket = CreateRegisteredPresentationWait(null, null);
            return ticket == null ? ScenarioCommandResult.CompletedNativeWait(0) : ScenarioCommandResult.Suspended(ticket);
        }

        private void RetireLoverGiftSelection()
        {
            var binding = loverGiftSelection;
            binding?.Retire();
            loverGiftSelection = null;
            if (binding != null && ReferenceEquals(loverDateSelection, binding.Panel)) loverDateSelection = null;
            if (binding != null && ReferenceEquals(callingDateGiftBinding, binding)) HideCallingDateGifts();
        }
    }
}
