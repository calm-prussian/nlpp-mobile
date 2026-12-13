using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Unity main-thread host for the platform-neutral ScenarioRuntime state machine.
    /// Timer tickets resume automatically; animation/dialogue/choice tickets are
    /// resumed by their owning Unity subsystem through ResumePending.
    /// </summary>
    public sealed class ScenarioRuntimeDriver : MonoBehaviour
    {
        private double timerDeadline = double.PositiveInfinity;
        private IScenarioTicketCompletionSource ticketCompletionSource;
        private bool paused;
        private double pausedAt;

        public ScenarioRuntime Runtime { get; private set; }
        public bool IsPaused => paused;

        public event Action<ScenarioAsyncTicket> Suspended;
        public event Action<uint> Completed;
        public event Action<Exception> Faulted;

        /// <summary>Pause polling without consuming a timer while an input overlay or app is suspended.</summary>
        public void SetPaused(bool value)
        {
            if (paused == value) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (value) pausedAt = now;
            else if (!double.IsPositiveInfinity(timerDeadline)) timerDeadline += now - pausedAt;
            paused = value;
        }

        public void Initialize(
            ScenarioGameState gameState,
            NativeCommandRegistry commands,
            IScenarioDispatchHandler dispatchHandler = null,
            IScenarioScriptResolver scriptResolver = null,
            IScenarioTicketCompletionSource completionSource = null)
        {
            if (Runtime != null &&
                (Runtime.Status == ScenarioRuntimeStatus.Running ||
                 Runtime.Status == ScenarioRuntimeStatus.Suspended))
            {
                throw new InvalidOperationException("Cannot reinitialize an active ScenarioRuntimeDriver.");
            }

            Initialize(new ScenarioRuntime(gameState, commands, dispatchHandler, scriptResolver), completionSource);
        }

        //Some native scene owners construct/guard their actual VM before the
        //Unity driver is attached. Do not replace it with a second runtime.
        public void Initialize(ScenarioRuntime runtime, IScenarioTicketCompletionSource completionSource = null)
        {
            if (Runtime != null && (Runtime.Status == ScenarioRuntimeStatus.Running || Runtime.Status == ScenarioRuntimeStatus.Suspended))
                throw new InvalidOperationException("Cannot reinitialize an active ScenarioRuntimeDriver.");
            if (runtime == null || runtime.Status != ScenarioRuntimeStatus.Idle)
                throw new ArgumentException("Attach the scene owner's unstarted runtime.", nameof(runtime));
            LovePlusProcessPersonEyesCommands.Retire(Runtime);
            LovePlusPhotoExhibitionTask.Retire(Runtime);
            Runtime?.MiniGameScriptProcess?.Dispose();
            Runtime = runtime;
            ticketCompletionSource = completionSource;
        }

        public ScenarioRuntimeStatus StartScenario(
            ScenarioObjectIr scenarioObject,
            int entrySelector = 0,
            IReadOnlyList<uint> arguments = null)
        {
            RequireRuntime();
            var status = Runtime.Start(scenarioObject, entrySelector, arguments);
            ObserveStatus(status);
            return status;
        }

        public ScenarioRuntimeStatus ResumePending(uint returnValue = 0)
        {
            RequireRuntime();
            if (Runtime.PendingTicket == null)
            {
                throw new InvalidOperationException("ScenarioRuntimeDriver has no pending ticket.");
            }

            timerDeadline = double.PositiveInfinity;
            var status = Runtime.Resume(Runtime.PendingTicket, returnValue);
            ObserveStatus(status);
            return status;
        }

        public ScenarioRuntimeStatus ResumeDialogueWithScriptCall(ScenarioAsyncTicket ticket, ulong token)
        {
            RequireRuntime();
            var status = Runtime.ResumeDialogueWithScriptCall(ticket, token);
            timerDeadline = double.PositiveInfinity;
            ObserveStatus(status);
            return status;
        }

        private void Update()
        {
            if (!paused)
            {
                try { LovePlusProcessPersonEyesCommands.Tick(Runtime); }
                catch (Exception exception)
                {
                    paused = true;
                    Faulted?.Invoke(exception);
                    return;
                }
            }
            if (paused || Runtime?.Status != ScenarioRuntimeStatus.Suspended || Runtime.PendingTicket == null)
            {
                return;
            }

            var ticket = Runtime.PendingTicket;
            if (ticket.Kind == ScenarioTicketKind.MiniGameScriptCall)
            {
                if (Runtime.MiniGameScriptProcess?.TryAdvance() == true) ObserveStatus(Runtime.Status);
                return;
            }
            if (ticket.Kind == ScenarioTicketKind.Timer &&
                Time.realtimeSinceStartupAsDouble >= timerDeadline)
            {
                ResumePending();
            }
            else if (ticket.Kind != ScenarioTicketKind.Timer &&
                     ticketCompletionSource != null &&
                     ticketCompletionSource.IsComplete(ticket))
            {
                ResumePending();
            }
        }

        private void ObserveStatus(ScenarioRuntimeStatus status)
        {
            switch (status)
            {
                case ScenarioRuntimeStatus.Suspended:
                    var ticket = Runtime.PendingTicket;
                    if (ticket.Kind == ScenarioTicketKind.Timer)
                    {
                        timerDeadline = Time.realtimeSinceStartupAsDouble + ticket.Payload / 1000.0;
                    }
                    Suspended?.Invoke(ticket);
                    break;
                case ScenarioRuntimeStatus.Completed:
                    timerDeadline = double.PositiveInfinity;
                    Completed?.Invoke(Runtime.ReturnValue);
                    break;
                case ScenarioRuntimeStatus.Faulted:
                    timerDeadline = double.PositiveInfinity;
                    Faulted?.Invoke(Runtime.Error);
                    break;
            }
        }

        private void RequireRuntime()
        {
            if (Runtime == null)
            {
                throw new InvalidOperationException("Call ScenarioRuntimeDriver.Initialize before starting a scene.");
            }
        }

        private void OnDestroy()
        {
            Runtime?.MiniGameScriptProcess?.Dispose();
            LovePlusProcessPersonEyesCommands.Retire(Runtime);
            LovePlusPhotoExhibitionTask.Retire(Runtime);
        }
    }
}
