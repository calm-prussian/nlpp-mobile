using System;

namespace LovePlus.Scenario
{
    /// <summary>Records the descriptor actually prepared by native33. Binding
    /// to a coordinate calculation alone would archive invisible accessories.</summary>
    public sealed class LovePlusLoverDatePresentationRecording : IDisposable
    {
        private readonly ScenarioRuntime runtime;
        private readonly LovePlusLoverDateScriptState date;
        private readonly Func<uint, LovePlusCoordinateAppearance> visibleAppearance;
        private readonly Func<uint> lighting;
        private readonly Func<ulong> cafeToken;
        private int cafeDepth;
        private bool disposed;
        public bool IsCafeCallActive => !disposed && cafeDepth > 0 && LovePlusProcessSelectionLogCommands.IsEnabled(runtime);

        public LovePlusLoverDatePresentationRecording(ScenarioRuntime runtime,
            LovePlusLoverDateScriptState date, Func<uint, LovePlusCoordinateAppearance> visibleAppearance,
            Func<uint> lighting, NativeCommandRegistry commands = null, Func<ulong> cafeToken = null)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            this.visibleAppearance = visibleAppearance ?? throw new ArgumentNullException(nameof(visibleAppearance));
            this.lighting = lighting ?? throw new ArgumentNullException(nameof(lighting));
            this.cafeToken = cafeToken;
            runtime.NativeCommandExecuted += Record;
            runtime.ScriptCallStarted += OnCall;
            runtime.ScriptCallReturned += OnReturn;
            runtime.ExecutionResumed += OnResume;
            //3f4180 resets315=1 at each top-level process start.1165's
            //secondary dispatcher accepts exactly one argument, exactly1.
            commands?.Register(1165, c =>
            {
                if (disposed || !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Select logging belongs to an expired Date process.");
                return LovePlusProcessSelectionLogCommands.ExecuteToggle(c);
            }, replace: true);
        }

        private void OnCall(ScenarioOperation operation, ScenarioObjectIr target)
        {
            if (disposed || date.IsReplay || cafeDepth != 0 || cafeToken == null) return;
            var token = cafeToken();
            if (token == 0 || operation == null || operation.op != "dispatch_token64") return;
            var called = (ulong)operation.target_route_high << 32 | operation.target_route_low | unchecked((uint)operation.entry_selector);
            if (called == token) cafeDepth = runtime.TokenCallDepth;
        }

        private void OnReturn(ScenarioObjectIr target, uint value)
        {
            //3e87bc runs after6f0048 lowered the depth. Nested child returns
            //retain310; only leaving the matched cafe frame clears it.
            if (cafeDepth != 0 && runtime.TokenCallDepth < cafeDepth) cafeDepth = 0;
        }

        private void OnResume(ScenarioAsyncTicket ticket, uint value)
        {
            if (disposed || date.IsReplay || !IsCafeCallActive || ticket.Kind != ScenarioTicketKind.Choice ||
                ticket.ChoiceListKind != ScenarioChoiceListKind.SceneData) return;
            date.RecordEventChoice(unchecked((ushort)value));
        }

        private void Record(NativeCommandContext command, ScenarioCommandResult result)
        {
            if (command.Operation.function_id != 33 || command.Arguments.Count == 0 ||
                command.RequireLastArgument() >= 3 || date.IsReplay) return;
            var pending = date.CaptureSnapshot().event_recording;
            if (pending == null || !pending.known)
                throw new InvalidOperationException("Date event recording owner is unavailable.");
            if (pending.pending == 0 || pending.index >= 8) return;
            if (!runtime.ScriptWeather.HasValue)
                throw new InvalidOperationException("Visible date recording requires actual process weather.");
            var appearance = visibleAppearance(command.RequireLastArgument());
            if (appearance == null) throw new InvalidOperationException("Visible date appearance was not prepared.");
            date.CommitEventAppearance(unchecked((short)runtime.ScriptBackground), runtime.ScriptWeather.Value,
                lighting(), appearance.ToNativeDescriptor(), LovePlusScriptProcessCommands.GetProcess(runtime)?.SceneWind);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            runtime.NativeCommandExecuted -= Record;
            runtime.ScriptCallStarted -= OnCall;
            runtime.ScriptCallReturned -= OnReturn;
            runtime.ExecutionResumed -= OnResume;
            cafeDepth = 0;
        }
    }
}
