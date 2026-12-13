using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    //58000c advances the app's shared TaskCB phase, including across535/533.
    //The default0 represents a newly constructed engine, not a new activity.
    public sealed class LovePlusFoodInputReadinessPhase
    {
        public uint Value { get; private set; }
        public LovePlusFoodInputReadinessPhase(uint initial = 0) { Value = initial; }
        public bool Advance()
        {
            Value = unchecked(Value + 1);
            if ((Value & 15) != 0) return false;
            Value = 0;
            return true;
        }
    }

    /// <summary>ScriptProcess taskcb and its temporary KVS. A native1 wait is
    /// completed by real input notifications or its original monotonic deadline.</summary>
    public sealed class LovePlusFoodInputSession : IDisposable
    {
        public const uint Ready = 0xf4749e1a, HerResult = 0x3fa17a50, FaceResult = 0xfc23c1e5,
            ChoiceResult = 0x78047bb2, MeResult = 0x7a80111f, HandTool = 0x8995bafc;
        internal const uint TaskHeart = 0xf680c5be;
        private static readonly uint[] Keys = { Ready, HerResult, FaceResult, ChoiceResult, MeResult, HandTool };
        private LovePlusProcessKvs processKvs = new LovePlusProcessKvs();
        private LovePlusProcessKvs taskKvs;
        private bool processKvsBound;
        private readonly Func<ulong> clock;
        private readonly Action<uint> sound;
        private readonly Action<bool> recordHerResult;
        private readonly byte replay;
        private ScenarioRuntime ownerRuntime;
        private LovePlusLoverScriptProcessState ownerProcess;
        private LovePlusLoverDateStageContext ownerStage;
        private byte Replay => ownerProcess?.Replay ?? replay;
        private bool waitActive, disposed;
        private ulong deadline;
        private LovePlusFoodInputReadinessPhase readiness = new LovePlusFoodInputReadinessPhase();
        private bool readinessAdvanced;
        private uint? pendingNative;
        private Func<LovePlusFoodInputSession, ScenarioAsyncTicket> createRegisteredWait;

        public static bool UsesRegisteredWait(uint native) =>
            native is 533 or 534 or 536 or 537 or 538 or 545 or 546 or 547 or 549 or 555;

        public static bool IsRegisteredWaitPending(ScenarioRuntime runtime, uint native, LovePlusFoodInputSession owner)
        {
            if (owner != null) return !owner.OwnsRuntime(runtime) || !owner.IsCommandComplete(native);
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            return process != null && native != 555 && (runtime.ProcessKvs?.Read(Ready) ?? 0) == 0;
        }

        internal static uint ExecuteDefault(NativeCommandContext context, Action<uint> playSound)
        {
            var runtime = context.Runtime;
            var native = (uint)context.Operation.function_id;
            var arity = (uint)context.Arguments.Count;
            var owner = runtime.FoodInput;
            if (owner != null)
            {
                owner.RequireRuntime(runtime);
                // A result-only binding has no input task factory or clock.
                if (native == 533 && !owner.HasOwner)
                    throw new NotSupportedException("foodcomuInit requires the active feeding input host.");
                return owner.Execute(native, context.Arguments);
            }
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process == null) return arity;
            if (native == 533)
                throw new NotSupportedException("foodcomuInit requires the active feeding input host.");
            if (native == 534) runtime.ProcessKvs?.Publish(Ready, 0);
            if (native == 556) ClearResults(runtime.ProcessKvs);
            if (native == 555)
            {
                owner = new LovePlusFoodInputSession(MonotonicNanoseconds, playSound, replay: process.Replay);
                owner.BindRuntime(runtime);
                return owner.Execute(native, context.Arguments);
            }
            return arity;
        }

        private static ulong MonotonicNanoseconds() => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
            (1000000000.0 / System.Diagnostics.Stopwatch.Frequency)));

        internal ScenarioAsyncTicket CreateDeadlineWaitTicket()
        {
            if (IsCommandComplete(555)) return null;
            var remaining = unchecked(deadline - clock());
            if (unchecked((long)remaining) <= 0) return null;
            return new ScenarioAsyncTicket(ScenarioTicketKind.Timer, (uint)((remaining + 999999) / 1000000), "food-input-deadline");
        }

        private static void ClearResults(LovePlusProcessKvs kvs)
        {
            if (kvs == null) return;
            for (var i = 0; i < Keys.Length - 1; i++) kvs.Publish(Keys[i], 0);
        }

        public void BindRegisteredWait(Func<LovePlusFoodInputSession, ScenarioAsyncTicket> createWait) =>
            createRegisteredWait = createWait ?? throw new ArgumentNullException(nameof(createWait));
        public uint ResumeValue { get; private set; }
        public LovePlusFoodInteractionState Input { get; private set; }
        public LovePlusFoodDragState Drag { get; private set; }
        public bool HasOwner => Input != null && !disposed;
        // EventScreenInfo control0 is a separate UI state: 537/538/545/546
        // reset input modes without calling23943c. Only admitted539/550 open
        // the hint and540/551 close it; never infer it from Choosing/FromHer.
        public bool TouchHintRequested { get; private set; }
        public bool AcceptsPointer => Input != null && (Input.FromHer || Input.FromMe || Input.Choosing);
        public uint PointerVersion { get; private set; }
        public ScenarioAsyncTicket PendingTicket { get; private set; }
        public event Action<uint, uint, uint> Message;

        public void BindReadinessPhase(LovePlusFoodInputReadinessPhase phase)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusFoodInputSession));
            if (phase == null) throw new ArgumentNullException(nameof(phase));
            if (ReferenceEquals(phase, readiness)) return;
            if (HasOwner || PendingTicket != null || readinessAdvanced)
                throw new InvalidOperationException("Food readiness phase must be bound before task execution.");
            readiness = phase;
        }

        public LovePlusFoodInputSession(Func<ulong> monotonicNanoseconds, Action<uint> sound = null,
            Action<bool> recordHerResult = null, byte replay = 0, IReadOnlyDictionary<uint, uint> existingProcessKeys = null)
        {
            clock = monotonicNanoseconds ?? throw new ArgumentNullException(nameof(monotonicNanoseconds));
            this.sound = sound; this.recordHerResult = recordHerResult; this.replay = replay;
            if (existingProcessKeys != null)
                foreach (var pair in existingProcessKeys) { processKvs.Register(pair.Key); processKvs.Publish(pair.Key, pair.Value); }
        }

        public void BindProcessKvs(LovePlusProcessKvs kvs)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusFoodInputSession));
            if (ReferenceEquals(processKvs, kvs)) return;
            if (processKvsBound && (ownerRuntime != null || HasOwner || PendingTicket != null))
                throw new InvalidOperationException("Active taskcb input cannot move to another process KVS.");
            if (!processKvsBound && kvs != null)
                foreach (var pair in processKvs)
                    if (!kvs.ContainsKey(pair.Key))
                    {
                        kvs.Register(pair.Key);
                        if (processKvs.TryReadPending(pair.Key, out var pending) && !pending) kvs.Publish(pair.Key, pair.Value);
                    }
            processKvs = kvs; processKvsBound = true;
        }

        private void BindRuntime(ScenarioRuntime runtime)
        {
            if (runtime == null || ReferenceEquals(ownerRuntime, runtime)) return;
            if (disposed || ownerRuntime != null || runtime.FoodInput != null)
                throw new InvalidOperationException("Food input cannot replace its VM owner.");
            BindProcessKvs(runtime.ProcessKvs);
            ownerRuntime = runtime;
            ownerStage = runtime.LoverDateStageContext;
            ownerProcess = runtime.LoverScriptProcess ?? ownerStage?.Process;
            runtime.FoodInput = this;
        }

        public bool OwnsRuntime(ScenarioRuntime runtime) => !disposed && processKvs?.IsDisposed != true &&
            runtime != null && (ownerRuntime == null || ReferenceEquals(runtime, ownerRuntime) &&
                ReferenceEquals(runtime.FoodInput, this) && ReferenceEquals(runtime.LoverDateStageContext, ownerStage) &&
                ReferenceEquals(runtime.LoverScriptProcess ?? ownerStage?.Process, ownerProcess) &&
                ownerStage?.IsDisposed != true && ownerStage?.IsCommandExecutionRetired != true);

        private bool IsCurrent => !disposed && processKvs?.IsDisposed != true &&
            (ownerRuntime == null || OwnsRuntime(ownerRuntime));

        private void RequireRuntime(ScenarioRuntime runtime)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusFoodInputSession));
            if (!OwnsRuntime(runtime)) throw new InvalidOperationException("Food input belongs to a retired or foreign Process.");
        }

        public uint Read(uint key) => Keys.Contains(key) ? processKvs?.Read(key) ?? 0 : 0;
        // Incoming notifications belong only to registered process keys.
        public void Notify(uint key, uint value)
        {
            if (!IsCurrent || !Keys.Contains(key)) return;
            processKvs?.Publish(key, value); //Original6d5fb8 publishes even zero.
        }
        public bool TryReadProcessPending(uint key, out bool pending)
        { pending = false; return Keys.Contains(key) && processKvs != null && processKvs.TryReadPending(key, out pending); }
        public IReadOnlyDictionary<uint, uint> CaptureValues() => processKvs == null
            ? new Dictionary<uint, uint>() : processKvs.Where(pair => Keys.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        public ulong Deadline => deadline;
        public bool WaitActive => waitActive;

        public uint Execute(uint native, IReadOnlyList<uint> args)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusFoodInputSession));
            if (!IsCurrent) throw new InvalidOperationException("Food input belongs to a retired Process.");
            var result = (uint)args.Count;
            var top = args.Count == 0 ? 0u : args[args.Count - 1];
            if (native == 533)
            {
                if (!HasOwner)
                {
                    LovePlusFoodInteractionState input = null;
                    void NotifyTask(uint key, uint value)
                    {
                        if (input != null && ReferenceEquals(Input, input)) Notify(key, value);
                    }
                    Input = input = new LovePlusFoodInteractionState(NotifyTask);
                    Drag = new LovePlusFoodDragState(NotifyTask);
                    taskKvs = new LovePlusProcessKvs();
                    taskKvs.Register(TaskHeart);
                    PointerVersion++;
                    foreach (var key in Keys)
                        processKvs?.Register(key); //Original6d6094 preserves an existing value, marks pending.
                    Notify(Ready, 0); Notify(HandTool, 1);
                }
                return result;
            }
            if (native == 534) { Notify(Ready, 0); Send(0x2c, 0, 0); return result; }
            if (native == 535)
            {
                if (HasOwner) ReleaseTask();
                return result;
            }
            if (native == 536) return result;
            if (native == 555)
            {
                if (Replay == 1 && unchecked((int)top) > 1000) top = 1000;
                deadline = unchecked(clock() + (ulong)top * 1000000);
                waitActive = true;
                return result;
            }
            if (native == 556) { ClearResults(processKvs); return result; }
            if (!HasOwner) return result;
            switch (native)
            {
                case 537: Send(0x28, 0x3bc76e1a, 0); break;
                case 538: Send(0x28, 0xdaabcaf9, 0); break;
                case 539:
                    if (Replay != 1 && args.Count == 1)
                    { Send(0x28, 0xdfcf08ab, top); TouchHintRequested=true; sound?.Invoke(0x1000354); }
                    break;
                case 540: Send(0x28, 0x6b883766, 0); TouchHintRequested=false; break;
                case 541:
                    result = Read(HerResult);
                    if (Replay != 1) recordHerResult?.Invoke(result != 0);
                    result = ownerProcess?.ArchiveFoodTouchResult(result) ?? result;
                    break;
                case 542: if (args.Count == 1) Send(0x28, 0xa7ce0b4d, top); break;
                case 543: Send(0x28, 0xbd345786, 0); break;
                case 544: result = Read(FaceResult); break;
                case 545: Send(0x28, 0x3bc75b51, 0); break;
                case 546: Send(0x28, 0xd33eb472, 0); break;
                case 547: Send(0x28, 0x9344a8b7, 0); break;
                case 548: result = Read(ChoiceResult); break;
                case 549: Send(0x28, 0xe8115344, 0); break;
                case 550:
                    if (Replay != 1 && args.Count == 1)
                    { Send(0x28, 0x8bbae42e, top); TouchHintRequested=true; sound?.Invoke(0x1000354); }
                    break;
                case 551: Send(0x28, 0xa4c01313, 0); TouchHintRequested=false; break;
                case 552: result = Read(MeResult); break;
                case 553: if (args.Count == 1) Send(0x2b, TaskHeart, top); break;
                case 554: if (args.Count == 1) Send(0x2b, TaskHeart, unchecked(0u - top)); break;
                case 557: result = Read(HandTool); break;
                default: throw new NotSupportedException("Unsupported original food input native: " + native);
            }
            return result;
        }

        private void Send(uint type, uint hash, uint value)
        {
            if (HasOwner && type == 0x28)
            {
                if (hash is 0x3bc76e1a or 0xdaabcaf9 or 0xdfcf08ab or 0x6b883766 or 0x3bc75b51 or 0xd33eb472
                    or 0x9344a8b7 or 0xe8115344 or 0x8bbae42e or 0xa4c01313)
                    PointerVersion++;
                Input.Send(hash, value, clock());
                Drag.Send(hash);
            }
            //57ff18 receives this in TaskCB+44, whose slots are distinct from Process+18c.
            if (type == 0x2b && taskKvs != null && taskKvs.TryRead(hash, out var previous))
            {
                taskKvs.Publish(hash, value);
                if (hash == TaskHeart && previous != value) taskKvs.Publish(hash, 0);
            }
            Message?.Invoke(type, hash, value);
        }

        private void ReleaseTask()
        {
            Input = null; Drag = null; PointerVersion++; TouchHintRequested=false;
            taskKvs?.Dispose(); taskKvs = null;
            if (processKvs?.IsDisposed == false) foreach (var key in Keys) processKvs.Remove(key);
        }

        public ScenarioAsyncTicket CreateAllWaitTicket()
        {
            if (!IsCurrent) return null;
            if (PendingTicket != null) return PendingTicket;
            if (IsComplete()) return null;
            pendingNative = null; ResumeValue = 0;
            return PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "food-input");
        }

        public bool AdvanceTouch(bool held, bool pressed, int nativeX, int nativeY)
        {
            if (!IsCurrent) return false;
            if (HasOwner) Drag.AdvanceNativeTouch(held, pressed, nativeX, nativeY);
            return Advance(held, pressed);
        }

        public bool Advance(bool available, bool pressed, bool originalFaceGestureAccepted = false)
        {
            if (!IsCurrent) return false;
            if (HasOwner)
            {
                Input.AdvanceFromHer(clock(), available, pressed);
                if (Input.Face && originalFaceGestureAccepted) Notify(FaceResult, 1);
                readinessAdvanced = true;
                if (readiness.Advance()) Notify(Ready, 1);
            }
            if (PendingTicket == null || !(pendingNative.HasValue ? IsCommandComplete(pendingNative.Value) : IsComplete())) return false;
            PendingTicket = null;
            return true;
        }

        private bool IsComplete()
        {
            if (HasOwner && Read(Ready) == 0) return false;
            return IsCommandComplete(555);
        }

        //3ec80c receives the original native ID, not an invented wait mode.
        public bool IsCommandComplete(uint native) => IsCurrent && EvaluateCommandCompletion(native, processKvs,
            Replay, deadline, clock(), ref waitActive, sound);

        public static bool EvaluateCommandCompletion(uint native, IReadOnlyDictionary<uint, uint> processKeys,
            byte replay, ulong deadline, ulong now, ref bool waitActive, Action<uint> sound = null)
        {
            uint ReadValue(uint key) => processKeys != null && processKeys.TryGetValue(key, out var value) ? value : 0;
            switch (native)
            {
                case 533: case 534: case 536: case 537: case 538:
                case 545: case 546: case 547: case 549:
                    return ReadValue(Ready) != 0;
                case 555:
                    if (replay == 1) return unchecked((long)(now - deadline)) >= 0;
                    if (!waitActive) return true;
                    if (unchecked((long)(now - deadline)) >= 0) { waitActive = false; return true; }
                    if (ReadValue(HerResult) == 0 && ReadValue(FaceResult) == 0 && ReadValue(ChoiceResult) == 0 && ReadValue(MeResult) == 0) return false;
                    if (ReadValue(HerResult) != 0 || ReadValue(MeResult) != 0) sound?.Invoke(0x1000349);
                    return true;
                default: return true;
            }
        }

        //These synchronous queries require the same taskcb/KVS owner as its
        //533/535 lifecycle. They do not create input or register a wait.
        public void ConfigureResultQueries(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            BindRuntime(runtime);
            foreach (var id in new uint[] { 544, 552, 557 })
                commands.Register(id, c =>
                {
                    RequireRuntime(c.Runtime);
                    return ScenarioCommandResult.Completed(Execute(id, c.Arguments));
                }, replace: true);
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            ConfigureResultQueries(commands, runtime);
            foreach (var id in Enumerable.Range(533, 25).Select(v => (uint)v).Where(v => v != 544 && v != 552 && v != 557))
                commands.Register(id, c =>
                {
                    RequireRuntime(c.Runtime);
                    var result = Execute(id, c.Arguments);
                    if (createRegisteredWait != null && UsesRegisteredWait(id))
                    {
                        if (PendingTicket != null) throw new InvalidOperationException("A food command is already pending.");
                        c.CompleteAfterAsyncRegistration = () =>
                        {
                            var ticket = createRegisteredWait(this);
                            return ticket == null ? ScenarioCommandResult.CompletedNativeWait(result) :
                                ScenarioCommandResult.Suspended(ticket, result, preserveNativeReturnValue: true);
                        };
                        return ScenarioCommandResult.Completed(result);
                    }
                    if (IsCommandComplete(id)) return ScenarioCommandResult.Completed(result);
                    if (PendingTicket != null) throw new InvalidOperationException("A food command is already pending.");
                    pendingNative = id; ResumeValue = result;
                    PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "food-input-" + id);
                    return ScenarioCommandResult.Suspended(PendingTicket, result, preserveNativeReturnValue: true);
                }, replace: true);
        }

        public void Dispose()
        {
            if (disposed) return;
            if (HasOwner) ReleaseTask();
            disposed = true; PendingTicket = null;
            if (ReferenceEquals(ownerRuntime?.FoodInput, this)) ownerRuntime.FoodInput = null;
            if (!processKvsBound) processKvs?.Dispose();
        }
    }
}
