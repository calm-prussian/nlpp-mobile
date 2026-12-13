using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed class LovePlusScenarioPlayerPresentationSink : IScenarioPresentationSink, IScenarioFacePresentationSink, IScenarioMotionQueuePresentationSink
    {
        public SceneDialogueLine CurrentDialogue { get; private set; }
        public IReadOnlyList<SceneChoiceCandidate> CurrentChoices { get; private set; } =
            Array.Empty<SceneChoiceCandidate>();

        public event Action<SceneDialogueLine> DialoguePresented;
        public event Action<IReadOnlyList<SceneChoiceCandidate>> ChoicesPresented;
        public event Action<uint> VoiceRequested;
        public event Action<uint, bool> MotionRequested;
        public event Action<uint, IReadOnlyList<uint>> MotionQueueRequested;
        public event Action<uint, bool> FaceRequested;
        public event Action<LovePlusFaceCommand> FaceCommandRequested;
        public event Action<uint> BackgroundRequested;

        public void PlayVoice(uint voiceId) => VoiceRequested?.Invoke(voiceId);

        public void PlayMotion(uint motionSelector, bool queued) =>
            MotionRequested?.Invoke(motionSelector, queued);

        public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> arguments) =>
            MotionQueueRequested?.Invoke(selector, arguments);

        public void SetFace(uint faceSelector, bool queued) =>
            SetFaceCommand(new LovePlusFaceCommand(faceSelector, queued));

        public void SetFaceCommand(LovePlusFaceCommand command)
        {
            FaceCommandRequested?.Invoke(command);
            FaceRequested?.Invoke(command.Selector, command.Queued);
        }

        public void SetBackground(uint backgroundSelector) =>
            BackgroundRequested?.Invoke(backgroundSelector);

        public void ShowDialogue(SceneDialogueLine line)
        {
            CurrentDialogue = line ?? throw new ArgumentNullException(nameof(line));
            CurrentChoices = Array.Empty<SceneChoiceCandidate>();
            DialoguePresented?.Invoke(line);
        }

        public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices)
        {
            if (choices == null || choices.Count < 2 || choices.Count > 6)
            {
                throw new FormatException("Scenario choices must contain two to six candidates.");
            }
            CurrentDialogue = null;
            CurrentChoices = choices.ToArray();
            ChoicesPresented?.Invoke(CurrentChoices);
        }

        internal void Reset()
        {
            CurrentDialogue = null;
            CurrentChoices = Array.Empty<SceneChoiceCandidate>();
        }
    }

    [Serializable]
    public sealed class LovePlusScenarioPlayerTraceEntry
    {
        public int sequence;
        public string kind;
        public int step;
        public int objectIndex;
        public int tokenDepth;
        public string block;
        public int sourceOffset;
        public long functionId;
        public string function;
        public uint[] arguments = Array.Empty<uint>();
        public string status;
        public string detail;
    }

    [Serializable]
    public sealed class LovePlusScenarioPlayerFault
    {
        public string kind;
        public string exceptionType;
        public string message;
        public int step;
        public int objectIndex;
        public int tokenDepth;
        public string block;
        public int sourceOffset;
        public long functionId;
        public string function;
        public uint[] arguments = Array.Empty<uint>();
    }

    [Serializable]
    internal sealed class LovePlusScenarioPlayerTraceDocument
    {
        public string schema = "loveplus-scenario-player-trace-v2";
        public string scenarioId;
        public int objectIndex;
        public int entrySelector;
        public string status;
        public string exportedAtUtc;
        public LovePlusScenarioPlayerFault fault;
        public ScenarioRuntimeDebugSnapshot debugSnapshot;
        public long[] nativeBreakpoints;
        public int[] sourceOffsetBreakpoints;
        public LovePlusScenarioPlayerTraceEntry[] events;
    }

    public static class LovePlusScenarioPlayerCommands
    {
        public static NativeCommandRegistry Create(
            LovePlusScenarioPlayerPresentationSink presentation,
            SceneDataPresentationCatalog sceneData,
            IScenarioBackgroundSink background = null)
        {
            var commands = LovePlusNativeCommands.CreateDefault(
                presentation,
                background: background,
                sceneDataCatalog: sceneData);
            RegisterPortable(commands, 1, _ => ScenarioCommandResult.Completed());
            //Presentation-only viewers have no Player/text record. A real
            //host that attaches one must retain the native102 body and argc.
            RegisterPortable(commands, 102, c => c.Runtime.ScriptTextCommands == null
                ? ScenarioCommandResult.Completed((uint)c.Arguments.Count)
                : LovePlusLoverScriptTextCommands.ExecuteBound(c));
            RegisterPortable(commands, 103, _ => ScenarioCommandResult.Completed());
            RegisterPortable(commands, 292, _ => ScenarioCommandResult.Completed(0));
            foreach (var functionId in new uint[] { 30, 31, 33, 34, 45, 66, 67, 69, 70 })
            {
                RegisterPortable(commands, functionId, _ => ScenarioCommandResult.Completed());
            }
            return commands;
        }

        private static void RegisterPortable(
            NativeCommandRegistry commands,
            uint functionId,
            NativeCommandHandler handler)
        {
            commands.Register(
                functionId,
                handler,
                NativeCommandImplementationStatus.Portable,
                true);
        }
    }

    public sealed class LovePlusScenarioPlayerSession : IDisposable
    {
        public const int MaximumTraceEntries = 4096;
        private readonly LovePlusLoadedScenario loaded;
        private readonly LovePlusScenarioPlayerPresentationSink presentation;
        private readonly IScenarioBackgroundSink background;
        private readonly List<LovePlusScenarioPlayerTraceEntry> trace =
            new List<LovePlusScenarioPlayerTraceEntry>();
        private readonly HashSet<long> nativeBreakpoints = new HashSet<long>();
        private readonly HashSet<int> sourceOffsetBreakpoints = new HashSet<int>();
        private static readonly HashSet<long> SkippablePresentationCommands =
            new HashSet<long>
            {
                6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19,
                23, 24, 25, 26, 27, 36, 37, 38, 40, 42, 43, 46, 47,
                50, 52, 53, 54, 55, 66, 67, 69, 70
            };
        private NativeCommandRegistry commands;
        private ScenarioGoldenTraceRecorder goldenTrace;
        private NativeCommandContext activeNative;
        private ScenarioOperation activeDispatch;
        private ScenarioOperation activeOperation;
        private LovePlusScenarioPlayerTraceEntry activeInstruction;
        private double timerRemainingMilliseconds;
        private int traceSequence;
        private int objectIndex;
        private int entrySelector;
        private bool disposed;

        public LovePlusScenarioPlayerSession(
            LovePlusLoadedScenario loadedScenario,
            LovePlusScenarioPlayerPresentationSink presentationSink = null,
            IScenarioBackgroundSink backgroundSink = null)
        {
            loaded = loadedScenario ?? throw new ArgumentNullException(nameof(loadedScenario));
            presentation = presentationSink ?? new LovePlusScenarioPlayerPresentationSink();
            background = backgroundSink;
        }

        public ScenarioRuntime Runtime { get; private set; }
        public LovePlusScenarioPlayerPresentationSink Presentation => presentation;
        public LovePlusScenarioPlayerFault Fault { get; private set; }
        public IReadOnlyList<LovePlusScenarioPlayerTraceEntry> Trace => trace;
        public bool IsPaused { get; private set; }
        public bool DebugMode { get; private set; }
        public bool BreakOnScriptCall { get; set; }
        public bool BreakOnError { get; set; } = true;
        public bool CanContinue => Runtime?.Status == ScenarioRuntimeStatus.Suspended &&
            Runtime.PendingTicket?.Kind != ScenarioTicketKind.Choice;
        public bool CanChoose => Runtime?.Status == ScenarioRuntimeStatus.Suspended &&
            Runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice;
        public bool CanDebugContinue => Runtime?.Status == ScenarioRuntimeStatus.DebugPaused;
        public bool CanSkipCurrentOperation => CanDebugContinue &&
            Runtime.CurrentDebugOperation?.op == "call_native" &&
            SkippablePresentationCommands.Contains(Runtime.CurrentDebugOperation.function_id) &&
            Runtime.CurrentDebugPause?.reason != ScenarioDebugPauseReason.ErrorBreakpoint;
        public IReadOnlyCollection<long> NativeBreakpoints => nativeBreakpoints;
        public IReadOnlyCollection<int> SourceOffsetBreakpoints => sourceOffsetBreakpoints;

        public event Action StateChanged;
        public event Action<LovePlusScenarioPlayerTraceEntry> TraceAppended;
        public event Action<LovePlusScenarioPlayerFault> Faulted;

        public NativeCommandRegistry CreateCommandRegistry() =>
            LovePlusScenarioPlayerCommands.Create(
                presentation,
                loaded.Presentations,
                background);

        public ScenarioRuntimeStatus Start(int? selectedObjectIndex = null, int? selectedEntrySelector = null)
            => StartInternal(false, selectedObjectIndex, selectedEntrySelector);

        public ScenarioRuntimeStatus StartDebug(
            int? selectedObjectIndex = null,
            int? selectedEntrySelector = null)
            => StartInternal(true, selectedObjectIndex, selectedEntrySelector);

        private ScenarioRuntimeStatus StartInternal(
            bool debugMode,
            int? selectedObjectIndex,
            int? selectedEntrySelector)
        {
            ThrowIfDisposed();
            ResetRuntime();
            DebugMode = debugMode;
            objectIndex = selectedObjectIndex ?? loaded.Entry.defaultObjectIndex;
            entrySelector = selectedEntrySelector ?? loaded.Entry.defaultEntrySelector;
            var scenarioObject = loaded.Document.RequireObject(objectIndex);
            scenarioObject.RequireEntryBySelector(entrySelector);
            loaded.Presentations?.ResetPresentationCursors();
            presentation.Reset();
            commands = CreateCommandRegistry();
            Runtime = new ScenarioRuntime(
                new ScenarioGameState(),
                commands,
                loaded.Presentations == null
                    ? null
                    : new TracingDispatchHandler(
                        new SceneDataPresentationDispatchHandler(
                            loaded.Presentations,
                            presentation),
                        this),
                loaded.Scripts);
            ApplyDebuggerSettings();
            AttachRuntime();
            goldenTrace = new ScenarioGoldenTraceRecorder(
                Runtime,
                loaded.Entry.id,
                "unity_scenario_player");
            var status = Runtime.Start(scenarioObject, entrySelector);
            ObserveSuspension();
            StateChanged?.Invoke();
            return status;
        }

        public ScenarioRuntimeStatus Restart() =>
            StartInternal(DebugMode, objectIndex, entrySelector);

        public bool AddNativeBreakpoint(long functionId)
        {
            ThrowIfDisposed();
            if (functionId <= 0 || functionId > uint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(functionId));
            }
            var added = nativeBreakpoints.Add(functionId);
            Runtime?.Debugger.AddNativeBreakpoint(functionId);
            StateChanged?.Invoke();
            return added;
        }

        public bool RemoveNativeBreakpoint(long functionId)
        {
            ThrowIfDisposed();
            var removed = nativeBreakpoints.Remove(functionId);
            Runtime?.Debugger.RemoveNativeBreakpoint(functionId);
            StateChanged?.Invoke();
            return removed;
        }

        public bool AddSourceOffsetBreakpoint(int sourceOffset)
        {
            ThrowIfDisposed();
            if (sourceOffset < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceOffset));
            }
            var added = sourceOffsetBreakpoints.Add(sourceOffset);
            Runtime?.Debugger.AddSourceOffsetBreakpoint(sourceOffset);
            StateChanged?.Invoke();
            return added;
        }

        public bool RemoveSourceOffsetBreakpoint(int sourceOffset)
        {
            ThrowIfDisposed();
            var removed = sourceOffsetBreakpoints.Remove(sourceOffset);
            Runtime?.Debugger.RemoveSourceOffsetBreakpoint(sourceOffset);
            StateChanged?.Invoke();
            return removed;
        }

        public void SetBreakOnScriptCall(bool enabled)
        {
            BreakOnScriptCall = enabled;
            if (Runtime != null)
            {
                Runtime.Debugger.PauseOnScriptCall = enabled;
            }
            StateChanged?.Invoke();
        }

        public void SetBreakOnError(bool enabled)
        {
            BreakOnError = enabled;
            if (Runtime != null)
            {
                Runtime.Debugger.PauseOnError = DebugMode && enabled;
            }
            StateChanged?.Invoke();
        }

        public ScenarioRuntimeStatus DebugContinue() =>
            ResumeDebug(ScenarioDebugRunMode.Continue);

        public ScenarioRuntimeStatus DebugStep() =>
            ResumeDebug(ScenarioDebugRunMode.StepOperation);

        public ScenarioRuntimeStatus DebugNextCommand() =>
            ResumeDebug(ScenarioDebugRunMode.NextCommand);

        public ScenarioRuntimeStatus SkipCurrentPresentationCommand()
        {
            ThrowIfDisposed();
            if (!CanSkipCurrentOperation)
            {
                throw new InvalidOperationException(
                    "The current operation is stateful, control-flow, waiting, or not a presentation command.");
            }
            var status = Runtime.SkipCurrentDebugOperation();
            ObserveSuspension();
            StateChanged?.Invoke();
            return status;
        }

        public ScenarioRuntimeDebugSnapshot CaptureDebugSnapshot() =>
            Runtime?.CaptureDebugSnapshot();

        public bool TryResolveCurrentSource(out ScenarioReadableSourceLocation location)
        {
            var snapshot = Runtime?.CaptureDebugSnapshot();
            var sourceOffsets = snapshot?.location?.sourceOffsets;
            if (sourceOffsets == null || sourceOffsets.Length == 0)
            {
                var fallback = snapshot?.location?.sourceOffset ?? -1;
                sourceOffsets = fallback < 0 ? Array.Empty<int>() : new[] { fallback };
            }
            return loaded.TryResolveReadableSource(
                Runtime?.CurrentScenarioObject,
                sourceOffsets,
                out location);
        }

        public void SetPaused(bool paused)
        {
            ThrowIfDisposed();
            IsPaused = paused;
            Append("pause", null, paused ? "paused" : "continued", null);
            StateChanged?.Invoke();
        }

        public ScenarioRuntimeStatus Continue()
        {
            ThrowIfDisposed();
            if (!CanContinue)
            {
                throw new InvalidOperationException("Scenario has no non-choice ticket to continue.");
            }
            IsPaused = false;
            return Resume(Runtime.PendingTicket, 0);
        }

        public ScenarioRuntimeStatus Choose(int zeroBasedIndex)
        {
            ThrowIfDisposed();
            if (!CanChoose)
            {
                throw new InvalidOperationException("Scenario is not waiting for a choice.");
            }
            var ticket = Runtime.PendingTicket;
            if (zeroBasedIndex < 0 || zeroBasedIndex >= presentation.CurrentChoices.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(zeroBasedIndex));
            }
            return Resume(ticket, ticket.EncodeChoiceIndex(zeroBasedIndex));
        }

        public void Tick(double elapsedMilliseconds)
        {
            if (disposed || IsPaused || elapsedMilliseconds <= 0 ||
                Runtime?.Status != ScenarioRuntimeStatus.Suspended ||
                Runtime.PendingTicket?.Kind != ScenarioTicketKind.Timer)
            {
                return;
            }
            timerRemainingMilliseconds -= elapsedMilliseconds;
            if (timerRemainingMilliseconds <= 0)
            {
                Resume(Runtime.PendingTicket, 0);
            }
        }

        public string ExportTraceJson()
        {
            ThrowIfDisposed();
            return JsonConvert.SerializeObject(
                new LovePlusScenarioPlayerTraceDocument
                {
                    scenarioId = loaded.Entry.id,
                    objectIndex = objectIndex,
                    entrySelector = entrySelector,
                    status = Runtime?.Status.ToString().ToLowerInvariant() ?? "idle",
                    exportedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    fault = Fault,
                    debugSnapshot = Runtime?.CaptureDebugSnapshot(),
                    nativeBreakpoints = nativeBreakpoints.OrderBy(value => value).ToArray(),
                    sourceOffsetBreakpoints = sourceOffsetBreakpoints.OrderBy(value => value).ToArray(),
                    events = trace.ToArray()
                },
                Formatting.Indented) + "\n";
        }

        public string ExportGoldenTraceJson()
        {
            ThrowIfDisposed();
            return goldenTrace?.ToJson();
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            ResetRuntime();
            disposed = true;
        }

        private ScenarioRuntimeStatus Resume(ScenarioAsyncTicket ticket, uint value)
        {
            try
            {
                var status = Runtime.Resume(ticket, value);
                ObserveSuspension();
                StateChanged?.Invoke();
                return status;
            }
            catch (Exception exception)
            {
                SetHostFault(exception);
                throw;
            }
        }

        private ScenarioRuntimeStatus ResumeDebug(ScenarioDebugRunMode mode)
        {
            ThrowIfDisposed();
            if (!CanDebugContinue)
            {
                throw new InvalidOperationException("Scenario is not paused at a debugger checkpoint.");
            }
            try
            {
                var status = Runtime.ResumeDebug(mode);
                ObserveSuspension();
                StateChanged?.Invoke();
                return status;
            }
            catch (Exception exception)
            {
                SetHostFault(exception);
                throw;
            }
        }

        private void ApplyDebuggerSettings()
        {
            Runtime.Debugger.PauseOnEntry = DebugMode;
            Runtime.Debugger.PauseOnError = DebugMode && BreakOnError;
            Runtime.Debugger.PauseOnScriptCall = BreakOnScriptCall;
            foreach (var functionId in nativeBreakpoints)
            {
                Runtime.Debugger.AddNativeBreakpoint(functionId);
            }
            foreach (var sourceOffset in sourceOffsetBreakpoints)
            {
                Runtime.Debugger.AddSourceOffsetBreakpoint(sourceOffset);
            }
        }

        private void ObserveSuspension()
        {
            if (Runtime?.Status == ScenarioRuntimeStatus.Suspended && Runtime.PendingTicket != null)
            {
                timerRemainingMilliseconds = Runtime.PendingTicket.Kind == ScenarioTicketKind.Timer
                    ? Runtime.PendingTicket.Payload
                    : double.PositiveInfinity;
                Append(
                    "suspend",
                    null,
                    Runtime.PendingTicket.Kind.ToString().ToLowerInvariant(),
                    Runtime.PendingTicket.ToString());
            }
        }

        private void AttachRuntime()
        {
            Runtime.OperationExecuting += OnOperationExecuting;
            Runtime.OperationExecuted += OnOperationExecuted;
            Runtime.OperationFailed += OnOperationFailed;
            Runtime.OperationSkipped += OnOperationSkipped;
            Runtime.ExecutionDebugPaused += OnExecutionDebugPaused;
            Runtime.TerminatorExecuting += OnTerminatorExecuting;
            Runtime.TerminatorExecuted += OnTerminatorExecuted;
            Runtime.TerminatorFailed += OnTerminatorFailed;
            Runtime.NativeCommandStarted += OnNativeStarted;
            Runtime.NativeCommandExecuted += OnNativeExecuted;
            Runtime.NativeCommandFailed += OnNativeFailed;
            Runtime.ScriptCallStarted += OnScriptCallStarted;
            Runtime.ScriptCallReturned += OnScriptCallReturned;
            Runtime.ExecutionResumed += OnExecutionResumed;
            Runtime.ExecutionCompleted += OnExecutionCompleted;
            Runtime.ExecutionFaulted += OnExecutionFaulted;
        }

        private void DetachRuntime()
        {
            if (Runtime == null)
            {
                return;
            }
            Runtime.OperationExecuting -= OnOperationExecuting;
            Runtime.OperationExecuted -= OnOperationExecuted;
            Runtime.OperationFailed -= OnOperationFailed;
            Runtime.OperationSkipped -= OnOperationSkipped;
            Runtime.ExecutionDebugPaused -= OnExecutionDebugPaused;
            Runtime.TerminatorExecuting -= OnTerminatorExecuting;
            Runtime.TerminatorExecuted -= OnTerminatorExecuted;
            Runtime.TerminatorFailed -= OnTerminatorFailed;
            Runtime.NativeCommandStarted -= OnNativeStarted;
            Runtime.NativeCommandExecuted -= OnNativeExecuted;
            Runtime.NativeCommandFailed -= OnNativeFailed;
            Runtime.ScriptCallStarted -= OnScriptCallStarted;
            Runtime.ScriptCallReturned -= OnScriptCallReturned;
            Runtime.ExecutionResumed -= OnExecutionResumed;
            Runtime.ExecutionCompleted -= OnExecutionCompleted;
            Runtime.ExecutionFaulted -= OnExecutionFaulted;
        }

        private void ResetRuntime()
        {
            goldenTrace?.Dispose();
            goldenTrace = null;
            DetachRuntime();
            Runtime = null;
            commands = null;
            activeNative = null;
            activeDispatch = null;
            activeOperation = null;
            activeInstruction = null;
            Fault = null;
            IsPaused = false;
            DebugMode = false;
            timerRemainingMilliseconds = double.PositiveInfinity;
            trace.Clear();
            traceSequence = 0;
        }

        private void OnNativeStarted(NativeCommandContext context)
        {
            activeNative = context;
            if (activeInstruction != null)
            {
                activeInstruction.arguments = context.Arguments.ToArray();
                TraceAppended?.Invoke(activeInstruction);
            }
        }

        private void OnNativeExecuted(
            NativeCommandContext context,
            ScenarioCommandResult result)
        {
            var implementation = context.CompatibilityFallback != null
                ? NativeCommandImplementationStatus.DevelopmentFallback
                : commands.GetImplementationStatus(checked((uint)context.Operation.function_id));
            UpdateActiveInstruction(
                implementation.ToString().ToLowerInvariant(),
                result.IsSuspended ? result.Ticket.ToString() : "return=" + result.ReturnValue,
                context.Arguments);
            activeNative = null;
        }

        private void OnNativeFailed(NativeCommandContext context, Exception exception)
        {
            activeNative = context;
            var implementation = commands.GetImplementationStatus(
                checked((uint)context.Operation.function_id));
            UpdateActiveInstruction(
                implementation == NativeCommandImplementationStatus.Unimplemented
                    ? "unimplemented"
                    : "faulted",
                exception.Message,
                context.Arguments);
        }

        private void OnScriptCallStarted(ScenarioOperation operation, ScenarioObjectIr target) =>
            Append("token64_call", operation, "entered", "target_object=" + target.index);

        private void OnScriptCallReturned(ScenarioObjectIr returned, uint value) =>
            Append("token64_return", null, "returned", "object=" + returned.index + ", value=" + value);

        private void OnExecutionResumed(ScenarioAsyncTicket ticket, uint value) =>
            Append("resume", null, ticket.Kind.ToString().ToLowerInvariant(), "value=" + value);

        private void OnExecutionCompleted(uint value, int steps)
        {
            Append("complete", null, "completed", "return=" + value + ", steps=" + steps);
            StateChanged?.Invoke();
        }

        private void OnExecutionFaulted(Exception exception)
        {
            var operation = activeNative?.Operation ?? activeDispatch ?? activeOperation;
            var arguments = activeNative?.Arguments;
            var implementation = ImplementationStatus(operation);
            Fault = new LovePlusScenarioPlayerFault
            {
                kind = implementation == NativeCommandImplementationStatus.Unimplemented
                    ? "unimplemented"
                    : "faulted",
                exceptionType = exception.GetType().FullName,
                message = exception.Message,
                step = Runtime?.ExecutedSteps ?? 0,
                objectIndex = Runtime?.ObjectIndex ?? -1,
                tokenDepth = Runtime?.TokenCallDepth ?? 0,
                block = Runtime?.CurrentBlockLabel,
                sourceOffset = FirstSourceOffset(operation),
                functionId = operation?.function_id ?? 0,
                function = operation?.function ?? operation?.op,
                arguments = arguments?.ToArray() ?? Array.Empty<uint>()
            };
            Append("fault", operation, Fault.kind, exception.Message, arguments);
            Faulted?.Invoke(Fault);
            StateChanged?.Invoke();
            activeNative = null;
            activeDispatch = null;
            activeOperation = null;
            activeInstruction = null;
        }

        private void SetHostFault(Exception exception)
        {
            Fault = new LovePlusScenarioPlayerFault
            {
                kind = "faulted",
                exceptionType = exception.GetType().FullName,
                message = exception.Message,
                step = Runtime?.ExecutedSteps ?? 0,
                objectIndex = Runtime?.ObjectIndex ?? -1,
                tokenDepth = Runtime?.TokenCallDepth ?? 0,
                block = Runtime?.CurrentBlockLabel,
                sourceOffset = -1
            };
            Faulted?.Invoke(Fault);
            StateChanged?.Invoke();
        }

        private void OnOperationExecuting(ScenarioOperation operation)
        {
            activeOperation = operation;
            var implementation = ImplementationStatus(operation);
            activeInstruction = Append(
                "instruction",
                operation,
                implementation.ToString().ToLowerInvariant(),
                "executing");
        }

        private void OnOperationExecuted(ScenarioOperation operation)
        {
            if (activeInstruction != null && activeInstruction.detail == "executing")
            {
                activeInstruction.detail = "completed";
                TraceAppended?.Invoke(activeInstruction);
            }
            activeOperation = null;
            activeInstruction = null;
        }

        private void OnOperationFailed(ScenarioOperation operation, Exception exception)
        {
            var implementation = ImplementationStatus(operation);
            UpdateActiveInstruction(
                implementation == NativeCommandImplementationStatus.Unimplemented
                    ? "unimplemented"
                    : "faulted",
                exception.Message);
        }

        private void OnOperationSkipped(ScenarioOperation operation)
        {
            Append(
                "instruction",
                operation,
                "skipped_once",
                "Development debugger presentation skip; return=0");
        }

        private void OnExecutionDebugPaused(ScenarioDebugPause pause)
        {
            Append(
                "debug_pause",
                Runtime.CurrentDebugOperation,
                pause.reason.ToString().ToLowerInvariant(),
                pause.message);
            StateChanged?.Invoke();
        }

        private void OnTerminatorExecuting(ScenarioTerminator terminator)
        {
            activeOperation = new ScenarioOperation
            {
                op = "terminator_" + (terminator?.op ?? "missing"),
                source_offsets = new[] { Runtime.CurrentBlockOffset }
            };
            activeInstruction = Append(
                "instruction",
                activeOperation,
                "verified",
                "executing");
        }

        private void OnTerminatorExecuted(ScenarioTerminator terminator)
        {
            OnOperationExecuted(activeOperation);
        }

        private void OnTerminatorFailed(ScenarioTerminator terminator, Exception exception)
        {
            UpdateActiveInstruction("faulted", exception.Message);
        }

        private NativeCommandImplementationStatus ImplementationStatus(ScenarioOperation operation)
        {
            if (operation == null)
            {
                return NativeCommandImplementationStatus.Faulted;
            }
            if (operation.op == "call_native")
            {
                return commands.GetImplementationStatus(checked((uint)operation.function_id));
            }
            switch (operation.op)
            {
                case "slot_snapshot":
                case "slot_write":
                case "drop_stack":
                case "dispatch_id":
                case "dispatch_id_group":
                case "dispatch_token64":
                    return NativeCommandImplementationStatus.Verified;
                default:
                    return operation.op?.StartsWith("terminator_", StringComparison.Ordinal) == true
                        ? NativeCommandImplementationStatus.Verified
                        : NativeCommandImplementationStatus.Unimplemented;
            }
        }

        private void UpdateActiveInstruction(
            string status,
            string detail,
            IReadOnlyList<uint> arguments = null)
        {
            if (activeInstruction == null)
            {
                return;
            }
            activeInstruction.status = status;
            activeInstruction.detail = detail;
            if (arguments != null)
            {
                activeInstruction.arguments = arguments.ToArray();
            }
            TraceAppended?.Invoke(activeInstruction);
        }

        private LovePlusScenarioPlayerTraceEntry Append(
            string kind,
            ScenarioOperation operation,
            string status,
            string detail,
            IReadOnlyList<uint> arguments = null)
        {
            var entry = new LovePlusScenarioPlayerTraceEntry
            {
                sequence = traceSequence++,
                kind = kind,
                step = Runtime?.ExecutedSteps ?? 0,
                objectIndex = Runtime?.ObjectIndex ?? -1,
                tokenDepth = Runtime?.TokenCallDepth ?? 0,
                block = Runtime?.CurrentBlockLabel,
                sourceOffset = FirstSourceOffset(operation),
                functionId = operation?.function_id ?? 0,
                function = operation?.function ?? operation?.op,
                arguments = arguments?.ToArray() ?? Array.Empty<uint>(),
                status = status,
                detail = detail
            };
            if (trace.Count == MaximumTraceEntries)
            {
                trace.RemoveAt(0);
            }
            trace.Add(entry);
            TraceAppended?.Invoke(entry);
            return entry;
        }

        private static int FirstSourceOffset(ScenarioOperation operation) =>
            operation?.source_offsets != null && operation.source_offsets.Length > 0
                ? operation.source_offsets[0]
                : -1;

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(LovePlusScenarioPlayerSession));
            }
        }

        private sealed class TracingDispatchHandler : IScenarioDispatchHandler
        {
            private readonly IScenarioDispatchHandler inner;
            private readonly LovePlusScenarioPlayerSession owner;

            public TracingDispatchHandler(
                IScenarioDispatchHandler inner,
                LovePlusScenarioPlayerSession owner)
            {
                this.inner = inner;
                this.owner = owner;
            }

            public ScenarioCommandResult Execute(
                ScenarioRuntime runtime,
                ScenarioOperation operation)
            {
                owner.activeDispatch = operation;
                try
                {
                    var result = inner.Execute(runtime, operation);
                    owner.Append(
                        "dispatch",
                        operation,
                        result.IsSuspended ? "suspended" : "completed",
                        operation.op == "dispatch_id_group"
                            ? "ids=" + string.Join(",", operation.dispatch_ids ?? Array.Empty<int>())
                            : "id=" + operation.dispatch_id);
                    owner.UpdateActiveInstruction(
                        "verified",
                        result.IsSuspended ? result.Ticket.ToString() : "completed");
                    owner.activeDispatch = null;
                    return result;
                }
                catch
                {
                    throw;
                }
            }
        }
    }
}
