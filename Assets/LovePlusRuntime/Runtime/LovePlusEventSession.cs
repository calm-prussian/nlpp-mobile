using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Executes one catalog-selected Scenario IR object at a time and commits the
    /// one-shot completion marker only after ScenarioRuntime completes successfully.
    /// A faulted or suspended event remains active and therefore cannot be saved by
    /// Save v1; callers must resume it or explicitly abandon it.
    /// </summary>
    public sealed class LovePlusEventSession
    {
        private readonly NativeCommandRegistry commands;
        private readonly IScenarioDispatchHandler dispatchHandler;
        private readonly IScenarioScriptResolver scriptResolver;

        public LovePlusEventSession(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            NativeCommandRegistry commands,
            IScenarioDispatchHandler dispatchHandler = null,
            IScenarioScriptResolver scriptResolver = null)
        {
            Progression = progression ?? throw new ArgumentNullException(nameof(progression));
            ScenarioState = scenarioState ?? throw new ArgumentNullException(nameof(scenarioState));
            this.commands = commands ?? throw new ArgumentNullException(nameof(commands));
            this.dispatchHandler = dispatchHandler;
            this.scriptResolver = scriptResolver;
        }

        public LovePlusProgressionState Progression { get; }
        public ScenarioGameState ScenarioState { get; }
        public LovePlusEventDefinition ActiveEvent { get; private set; }
        public ScenarioRuntime Runtime { get; private set; }
        public bool CanSave => ActiveEvent == null && Progression.IsAtEventBoundary;

        public bool TryStartNext(
            LovePlusEventCatalog catalog,
            Func<LovePlusEventDefinition, ScenarioObjectIr> scenarioResolver,
            out LovePlusEventDefinition selectedEvent,
            IReadOnlyList<uint> arguments = null,
            int stepBudget = 100000)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }
            if (scenarioResolver == null)
            {
                throw new ArgumentNullException(nameof(scenarioResolver));
            }
            if (ActiveEvent != null)
            {
                throw new InvalidOperationException(
                    $"Cannot select another event while {ActiveEvent.EventId} is active.");
            }

            selectedEvent = catalog.SelectNext(Progression, ScenarioState);
            if (selectedEvent == null)
            {
                return false;
            }

            var scenarioObject = scenarioResolver(selectedEvent) ??
                throw new InvalidOperationException(
                    $"Scenario resolver returned null for event {selectedEvent.EventId}.");
            ActiveEvent = selectedEvent;
            Progression.BeginEvent(selectedEvent.EventId);
            Runtime = new ScenarioRuntime(
                ScenarioState, commands, dispatchHandler, scriptResolver);
            Runtime.ExecutionCompleted += OnExecutionCompleted;
            try
            {
                Runtime.Start(
                    scenarioObject,
                    selectedEvent.EntrySelector,
                    arguments,
                    stepBudget);
            }
            catch
            {
                DetachRuntime();
                Progression.AbortActiveEvent();
                ActiveEvent = null;
                throw;
            }
            return true;
        }

        public ScenarioRuntimeStatus Resume(
            ScenarioAsyncTicket ticket,
            uint returnValue = 0,
            int stepBudget = 100000)
        {
            if (Runtime == null || ActiveEvent == null)
            {
                throw new InvalidOperationException("No LovePlus event is active.");
            }
            return Runtime.Resume(ticket, returnValue, stepBudget);
        }

        public void AbandonActiveEvent()
        {
            if (ActiveEvent == null)
            {
                return;
            }
            if (Runtime != null &&
                (Runtime.Status == ScenarioRuntimeStatus.Running ||
                 Runtime.Status == ScenarioRuntimeStatus.Ready))
            {
                throw new InvalidOperationException("Cannot abandon a running ScenarioRuntime.");
            }

            DetachRuntime();
            Progression.AbortActiveEvent();
            ActiveEvent = null;
        }

        private void OnExecutionCompleted(uint returnValue, int executedSteps)
        {
            var completedEvent = ActiveEvent;
            if (completedEvent == null)
            {
                throw new InvalidOperationException("ScenarioRuntime completed without an active event.");
            }

            DetachRuntime();
            Progression.CompleteActiveEvent(recordCompletion: !completedEvent.Repeatable);
            ActiveEvent = null;
        }

        private void DetachRuntime()
        {
            if (Runtime != null)
            {
                Runtime.ExecutionCompleted -= OnExecutionCompleted;
            }
        }
    }
}
