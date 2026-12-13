using System;
using System.Collections.Generic;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverDateSelectionPanel loverDateSelection;
        private AbilitySelectionBinding loverDateAbilitySelection;

        private sealed class AbilitySelectionBinding
        {
            public LovePlusLoverDatePreparation Preparation;
            public ScenarioRuntime Runtime;
            public Func<bool> CurrentOwner;
            public LovePlusLoverDateSelectionPanel Panel;
            public bool Retired;
            public bool IsCurrent(ScenarioRuntime runtime) => !Retired && ReferenceEquals(Runtime, runtime) &&
                CurrentOwner() && Runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted);
            public void Retire()
            {
                if (Retired) return;
                Retired = true;
                Preparation.RetireAbilitySelection();
                Panel?.Dispose();
            }
        }

        private ScenarioCommandResult ShowLoverDateAbilitySelection(bool registered)
        {
            var owner = loverDateSession;
            if (registered) return OpenLoverAbilitySelection(owner.Preparation,
                () => ReferenceEquals(loverDateSession, owner));
            return OpenLoverSelectionWait(135, registered, "lover-date-preparation", () => ReferenceEquals(loverDateSession, owner),
                (current, completed) =>
                {
                    StopLoverDateSelectionUi();
                    loverDateSelection = LovePlusLoverDateSelectionPanel.ShowAbility(safeAreaRoot, uiFont, owner.Preparation, () =>
                    {
                        loverDateSelection = null;
                        completed();
                    }, current, tutorialSlot: persistentSession);
                    EndScenarioLoadingPresentation();
                });
        }

        private ScenarioCommandResult OpenLoverAbilitySelection(LovePlusLoverDatePreparation preparation, Func<bool> currentOwner)
        {
            var runtime = scenarioDriver.Runtime;
            var binding = loverDateAbilitySelection;
            if (binding != null && (!ReferenceEquals(binding.Preparation, preparation) || !binding.IsCurrent(runtime)))
            {
                RetireLoverAbilitySelection();
                binding = null;
            }
            var created = preparation.BeginAbilitySelection();
            if (binding == null)
            {
                binding = new AbilitySelectionBinding { Preparation = preparation, Runtime = runtime, CurrentOwner = currentOwner };
                loverDateAbilitySelection = binding;
                runtime.ExecutionCompleted += (_, steps) =>
                {
                    if (ReferenceEquals(loverDateAbilitySelection, binding)) RetireLoverAbilitySelection();
                };
            }
            if (created)
            {
                StopLoverDateSelectionUi();
                bool Current() => ReferenceEquals(loverDateAbilitySelection, binding) &&
                    binding.IsCurrent(scenarioDriver?.Runtime) && preparation.AbilitySelectionActive && !preparation.AbilitySelectionReady;
                loverDateSelection = LovePlusLoverDateSelectionPanel.ShowAbility(safeAreaRoot, uiFont, preparation,
                    () => loverDateSelection = null, Current, preparation.SubmitAbilitySelection, persistentSession);
                binding.Panel = loverDateSelection;
                //135 is p900's first visible input, before any dialogue. The
                //scene-load hold must transfer to real asset loads here;
                //waiting for dialogue would leave a white loading page behind
                //the selection and keep normal host polling frozen.
                EndScenarioLoadingPresentation();
            }
            //A full registration bank retains the child, but only its actual
            //135 predicate may publish it. A later call reuses the same input.
            var ticket = CreateRegisteredPresentationWait(null, null);
            return ticket == null ? ScenarioCommandResult.CompletedNativeWait(0) : ScenarioCommandResult.Suspended(ticket);
        }

        private void RetireLoverAbilitySelection()
        {
            var binding = loverDateAbilitySelection;
            binding?.Retire();
            loverDateAbilitySelection = null;
            if (binding != null && ReferenceEquals(loverDateSelection, binding.Panel)) loverDateSelection = null;
        }

        private ScenarioCommandResult ShowLoverDateGiftSelection(bool registered)
        {
            var owner = loverDateSession;
            if (registered) return OpenLoverGiftSelection(owner.State, owner.Progression.LoverMode.Inventory,
                () => ReferenceEquals(loverDateSession, owner), (current, submit) =>
                    ShowSharedGiftPanel(owner.Preparation.GiftCandidates, owner.Progression.LoverMode.Inventory, submit, current, () => { }));
            return OpenLoverSelectionWait(968, registered, "lover-date-preparation", () => ReferenceEquals(loverDateSession, owner),
                (current, completed) => ShowSharedGiftPanel(owner.Preparation.GiftCandidates, owner.Progression.LoverMode.Inventory,
                    owner.Preparation.SelectGift, current, completed));
        }

        private void ShowSharedGiftPanel(Func<IReadOnlyList<int>> candidates, LovePlusLoverItemInventory inventory,
            Action<int?> select, Func<bool> current, Action completed)
        {
            StopLoverDateSelectionUi();
            LovePlusLoverDateSelectionPanel panel = null;
            panel = LovePlusLoverDateSelectionPanel.ShowGift(safeAreaRoot, uiFont, candidates, inventory,
                current, item => { if (current()) select(item); }, () =>
                {
                    // A registered native968 becomes ready during select().
                    // Retire this page even when that invalidates input; never
                    // clear a replacement page owned by another process.
                    if (ReferenceEquals(loverDateSelection, panel)) loverDateSelection = null;
                    if (current()) completed();
                });
            loverDateSelection = panel;
            EndScenarioLoadingPresentation();
        }

        private ScenarioCommandResult OpenLoverSelectionWait(uint native, bool registered, string label, Func<bool> currentOwner,
            Action<Func<bool>, Action> show)
        {
            var runtime = scenarioDriver.Runtime;
            var completed = false;
            var ticket = registered
                ? CreateRegisteredPresentationWait(null, null, taskNative: native, taskPending: () => !completed)
                : new ScenarioAsyncTicket(ScenarioTicketKind.Platform, native, label);
            if (ticket == null) throw new InvalidOperationException("The active date selection needs a wait ticket.");
            bool Current() => !completed && currentOwner() && ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                ReferenceEquals(runtime.PendingTicket, ticket);
            show(Current, () =>
            {
                if (!Current()) return;
                completed = true;
                if (!registered) scenarioDriver.ResumePending();
            });
            return ScenarioCommandResult.Suspended(ticket);
        }

        private void StopLoverDateSelectionUi()
        {
            loverDateSelection?.Dispose();
            loverDateSelection = null;
        }
    }
}
