using System;

namespace LovePlus.Scenario
{
    /// <summary>The minigame presentation script and its single-slot response mailbox.</summary>
    public sealed class LovePlusMiniGameScriptProcess : IDisposable
    {
        private readonly ScenarioRuntime runtime;
        private ulong queuedResponse;
        private bool disposed;

        public LovePlusMiniGameScriptProcess(ScenarioRuntime runtime)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            if (runtime.Status != ScenarioRuntimeStatus.Idle || !runtime.HasScriptCallback ||
                runtime.MiniGameScriptProcess != null)
                throw new ArgumentException("Attach a new minigame VM with a script resolver.", nameof(runtime));
            runtime.MiniGameScriptProcess = this;
            runtime.ExecutionFinalizing += OnFinalizing;
            runtime.ExecutionFaulted += OnFaulted;
        }

        // 504934 / 4e9bd0 pass object 0, selector 0 from the 7ee758 table.
        public static ulong StartToken(int girl) => girl switch
        {
            0 => 0x1400861f40000000ul,
            1 => 0x0b00861f40000000ul,
            2 => 0x0100861f40000000ul,
            _ => throw new ArgumentOutOfRangeException(nameof(girl))
        };

        // 52b5dc replaces the queued token if another response arrives before polling.
        public bool TryQueueResponse(ulong token)
        {
            if (disposed) return false;
            if (token == 0) throw new ArgumentOutOfRangeException(nameof(token));
            queuedResponse = token;
            return true;
        }

        public bool TryAdvance()
        {
            var ticket = runtime.PendingTicket;
            if (disposed || runtime.Status != ScenarioRuntimeStatus.Suspended ||
                ticket?.Kind != ScenarioTicketKind.MiniGameScriptCall)
                return false;
            // State 6 releases opcode87 on the next poll even when no response is queued.
            var token = queuedResponse;
            queuedResponse = 0;
            try
            {
                // The formal 134 loop has already drained its earlier scene waits.
                if (runtime.RegisteredAsyncCommands.Count != 1 || runtime.RegisteredAsyncCommands[0] != 558)
                    throw new NotSupportedException("The minigame tick has additional registered presentation waits.");
                runtime.ResumeMiniGameWithScriptCall(ticket, token);
            }
            catch (Exception error)
            {
                runtime.ReportExternalFailure(error);
            }
            return true;
        }

        internal static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var argc = (uint)command.Arguments.Count;
            if (command.Runtime.MiniGameScriptProcess == null) return ScenarioCommandResult.Completed(argc);
            // 52b418 / 52b430 classify 558 only on the specialized Process.
            command.CompleteAfterAsyncRegistration = () => ScenarioCommandResult.Suspended(
                new ScenarioAsyncTicket(ScenarioTicketKind.MiniGameScriptCall, label: "mgScriptCall"),
                argc, preserveNativeReturnValue: true);
            return ScenarioCommandResult.Completed(argc);
        }

        private void OnFinalizing(uint _, int __) => Dispose();
        private void OnFaulted(Exception _) => Dispose();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            queuedResponse = 0;
            runtime.MiniGameScriptProcess = null;
            runtime.ExecutionFinalizing -= OnFinalizing;
            runtime.ExecutionFaulted -= OnFaulted;
        }
    }
}
