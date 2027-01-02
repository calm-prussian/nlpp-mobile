using System;
using System.Collections.Generic;
using LovePlus.Diagnostics;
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
        private long observedTicketId = -1;
        private double ticketActiveElapsedSeconds;
        private int ticketSoftLockWarnStage;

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
            TrackPotentialSoftLock(ticket);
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
                    observedTicketId = ticket?.Id ?? -1;
                    ticketActiveElapsedSeconds = 0.0;
                    ticketSoftLockWarnStage = 0;
                    if (ticket.Kind == ScenarioTicketKind.Timer)
                    {
                        timerDeadline = Time.realtimeSinceStartupAsDouble + ticket.Payload / 1000.0;
                    }
                    Suspended?.Invoke(ticket);
                    break;
                case ScenarioRuntimeStatus.Completed:
                    timerDeadline = double.PositiveInfinity;
                    observedTicketId = -1;
                    Completed?.Invoke(Runtime.ReturnValue);
                    break;
                case ScenarioRuntimeStatus.Faulted:
                    timerDeadline = double.PositiveInfinity;
                    observedTicketId = -1;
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

        private void TrackPotentialSoftLock(ScenarioAsyncTicket ticket)
        {
            if (ticket == null) return;
            if (ticket.Id != observedTicketId)
            {
                observedTicketId = ticket.Id;
                ticketActiveElapsedSeconds = 0.0;
                ticketSoftLockWarnStage = 0;
                return;
            }

            if (ticket.Kind == ScenarioTicketKind.Dialogue ||
                ticket.Kind == ScenarioTicketKind.Choice ||
                ticket.Kind == ScenarioTicketKind.Touch ||
                ticket.Kind == ScenarioTicketKind.MiniGameScriptCall ||
                ticket.Kind == ScenarioTicketKind.Platform)
            {
                return;
            }

            if (ticket.Kind == ScenarioTicketKind.Timer)
            {
                if (double.IsInfinity(timerDeadline) || Time.realtimeSinceStartupAsDouble < timerDeadline + 3.0)
                    return;
            }

            ticketActiveElapsedSeconds += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            var threshold1 = ticket.Kind == ScenarioTicketKind.Audio ? 22.0 : 12.0;
            var threshold2 = ticket.Kind == ScenarioTicketKind.Audio ? 45.0 : 30.0;
            var nextStage = ticketActiveElapsedSeconds >= threshold2 ? 2
                : ticketActiveElapsedSeconds >= threshold1 ? 1
                : 0;
            if (nextStage <= ticketSoftLockWarnStage) return;
            ticketSoftLockWarnStage = nextStage;

            var svc = LovePlusDiagnosticLogger.RuntimeService;
            if (svc == null) return;

            var sinkDetail = (ticketCompletionSource as ScenarioTicketCompletionSet)?.DescribeDiagnosticState(ticket)
                ?? ticketCompletionSource?.GetType().Name
                ?? "null-completion-source";
            var regAsync = Runtime.RegisteredAsyncCommands != null && Runtime.RegisteredAsyncCommands.Count > 0
                ? string.Join(",", Runtime.RegisteredAsyncCommands)
                : "none";
            var scriptObj = Runtime.CurrentScenarioObject;
            svc.MarkSessionAbnormal();
            svc.Log(
                "SOFTLOCK",
                DiagnosticLevel.Warn,
                $"剧情异步票据等待已超过 {ticketActiveElapsedSeconds:F1}s 未完成: " +
                $"ticket={ticket.Kind}({ticket.Label ?? "-"}, payload={ticket.Payload}) | " +
                $"script={scriptObj?.DiagnosticLabel ?? "?"}#{scriptObj?.index ?? -1}@{Runtime.CurrentBlockLabel} | " +
                $"registeredAsync=[{regAsync}] | sinks={sinkDetail}");
            svc.Flush(timeoutMs: 400, flushToDisk: true);
        }
    }
}
