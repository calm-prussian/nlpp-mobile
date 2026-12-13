using System;

namespace LovePlus.Scenario
{
    /// <summary>Mode4 free-time menu boundary. A host must present actual input
    /// and acknowledge closing; no timeout, reaction, or successful touch is invented.</summary>
    public sealed class LovePlusLoverFreeTimeSession : IScenarioTicketCompletionSource, IDisposable
    {
        private readonly Action<LovePlusLoverFreeTimeSession, int> show;
        private readonly Action<int> close;
        private ScenarioAsyncTicket waitTicket;
        private bool closing, closeFinished, disposed;
        private bool presentationUpdates;
        private byte closeStep;
        private int generation;
        private LovePlusLoverScriptProcessState process;
        private LovePlusLoverFreeTimeTaskState localTask, observedTask;
        private Func<bool> specialCameraPermission;
        private Func<bool> prepareCamera;
        private bool showPending;
        private bool cameraActionAllowed;
        public LovePlusLoverFreeTimeTaskState Task => process?.CurrentFreeTimeTask ?? (process == null ? localTask : null);
        public LovePlusLoverFreeTimeRequest Request => Task?.Request;
        public bool IsActive => Request != null;
        public uint State => Task?.State ?? 0;
        public byte EndType => Task?.EndType ?? 0;
        public int Generation => generation;
        public bool AllowsSpecialInteraction => Request?.AllowsSpecialInteraction == true && cameraActionAllowed;

        // The supplied observation belongs to the actual global CameraUI and
        // film owner. Reading it must not create a camera or refill its film.
        public void BindSpecialCameraPermission(Func<bool> permission) =>
            specialCameraPermission = permission ?? throw new ArgumentNullException(nameof(permission));

        public void BindCameraPreparation(Func<bool> prepare) =>
            prepareCamera = prepare ?? throw new ArgumentNullException(nameof(prepare));

        // A legacy close callback represents the completed native step6.
        // A frame-driven panel acknowledges disappearance first, then advances
        // the original step2/step6 transitions on its presentation updates.
        public void BindPresentationUpdates() => presentationUpdates = true;

        public void AdvancePresentation()
        {
            if (disposed) return;
            if (showPending)
            {
                TryShow();
                return;
            }
            if (!presentationUpdates || !closing || !closeFinished ||
                Task == null || !ReferenceEquals(Task, observedTask)) return;
            if (closeStep == 2) closeStep = 6;
            else if (closeStep == 6) Task.CompleteClose();
        }

        public LovePlusLoverFreeTimeSession(Action<LovePlusLoverFreeTimeSession, int> show, Action<int> close)
        {
            this.show = show ?? throw new ArgumentNullException(nameof(show));
            this.close = close ?? throw new ArgumentNullException(nameof(close));
        }

        public void BindProcess(LovePlusLoverScriptProcessState owner)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFreeTimeSession));
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (ReferenceEquals(process, owner)) return;
            if (process != null && Task != null)
                throw new InvalidOperationException("An existing free-time task belongs to another Process.");
            if (localTask != null && owner.CurrentFreeTimeTask != null && !ReferenceEquals(localTask, owner.CurrentFreeTimeTask))
                throw new InvalidOperationException("Independent free-time tasks cannot be merged.");
            owner.BindFreeTimePresentation(this);
            process?.UnbindFreeTimePresentation(this);
            process = owner;
            if (localTask != null)
            {
                var task = localTask; localTask = null;
                if (owner.CurrentFreeTimeTask == null) owner.InstallFreeTimeTask(task);
            }
            ObserveTask(owner.CurrentFreeTimeTask);
        }

        internal void ObserveTask(LovePlusLoverFreeTimeTaskState task)
        {
            if (ReferenceEquals(observedTask, task)) return;
            generation++;
            observedTask = task;
            waitTicket = task == null ? null : new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation, 0, "lover-free-time");
            closing = closeFinished = false;
            closeStep = 0;
            showPending = false;
        }

        private LovePlusLoverFreeTimeTaskState EnsureTask()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFreeTimeSession));
            if (process != null) return process.GetOrCreateFreeTimeTask();
            if (localTask == null) { localTask = new LovePlusLoverFreeTimeTaskState(); ObserveTask(localTask); }
            return localTask;
        }

        public void Start(LovePlusLoverFreeTimeRequest request)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFreeTimeSession));
            if (request == null) throw new ArgumentNullException(nameof(request));
            End(); //525 releases the previous process task before constructing another.
            var task = new LovePlusLoverFreeTimeTaskState(request);
            if (process != null) process.InstallFreeTimeTask(task);
            else { localTask = task; ObserveTask(task); }
            try
            {
                showPending = true;
                TryShow();
            }
            catch { End(); throw; }
        }

        private void TryShow()
        {
            if (!showPending || prepareCamera?.Invoke() == false) return;
            var request = Request;
            // Mode3's previously installed UI special latch has a separate
            // producer. Preserve that existing path until it is recovered.
            cameraActionAllowed = request.Mode == 3 || !request.AllowsSpecialInteraction ||
                specialCameraPermission?.Invoke() != false;
            showPending = false;
            show(this, generation);
        }

        public bool SubmitMenu(int session, int menuId)
        {
            if (!Accepts(session) || !Request.IsMenuEnabled(menuId)) return false;
            Request.TryResolveMenuResult(menuId, out var result);
            BeginClose(result);
            return true;
        }

        //Input callbacks correspond to457c5c and72d4b4, respectively. The host
        //must supply their actual outcomes, not translate any tap into success.
        public bool SubmitBackgroundFeedback(int session, bool specialAction)
        {
            if (!Accepts(session)) return false;
            if (specialAction && !AllowsSpecialInteraction) return false;
            BeginClose(specialAction ? (byte)4 : (byte)0);
            return true;
        }

        private bool Accepts(int session) => !disposed && IsActive && !showPending && session == generation &&
            ReferenceEquals(Task, observedTask) && !closing && !Task.EndRequested && !Task.CompletionReady;
        private void BeginClose(byte result)
        {
            Task.RequestEnd(result);
            TryBeginClose();
        }

        private void TryBeginClose()
        {
            var task = Task;
            if (disposed || task == null || !ReferenceEquals(task, observedTask) || task.Request == null ||
                closing || !task.CanBeginClose) return;
            task.BeginClose();
            closing = true;
            closeStep = 2;
            close(generation);
        }

        public bool CompleteClose(int session)
        {
            if (disposed || !IsActive || session != generation || !ReferenceEquals(Task, observedTask) ||
                !closing || closeFinished) return false;
            closeFinished = true;
            if (!presentationUpdates) Task.CompleteClose();
            return true;
        }

        //Pure inspection: only the actual registered526 predicate may receive
        //the acknowledgement. Other audio/motion waits must not consume it.
        public ScenarioAsyncTicket CreateAllWaitTicket() => !disposed && Task != null &&
            ReferenceEquals(Task, observedTask) && !Task.CompletionReady ? waitTicket : null;
        public bool PollRegistered526()
        {
            var task = Task;
            if (disposed || task == null || !ReferenceEquals(task, observedTask)) return false;
            var busy = task.PollBusy(); //Sample old89 before a synchronous UI callback can close.
            if (!presentationUpdates && closing && closeFinished) task.CompleteClose();
            TryBeginClose();
            return busy;
        }
        public bool IsComplete(ScenarioAsyncTicket ticket) => !disposed && ticket != null &&
            ReferenceEquals(ticket, waitTicket) && ReferenceEquals(Task, observedTask) && !PollRegistered526();

        public void End()
        {
            var wasOpen = IsActive && !showPending && !closing;
            var oldGeneration = generation;
            if (process != null) process.ReleaseFreeTimeTask();
            else { localTask?.Retire(); localTask = null; ObserveTask(null); }
            if (wasOpen) close(oldGeneration);
        }

        public void Configure(NativeCommandRegistry commands, LovePlusLoverDateScriptState date, int dateType, LovePlusLoverItemInventory inventory = null,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance = null)
        {
            if (commands == null || date == null) throw new ArgumentNullException();
            var validate = ConfigureQueries(commands);
            commands.Register(525, c =>
            {
                validate(c);
                if (c.Arguments.Count < 2) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                var mode = unchecked((byte)c.RequireArgument(c.Arguments.Count - 2));
                if (mode == 3) Start(LovePlusLoverFreeTimeRequest.ForSpecialDate(c.RequireLastArgument(), date, dateType,
                    dateType == 3 && LovePlusLoverFreeTimeRequest.HasAccessoryTopics(visibleAppearance?.Invoke(c.RequireLastArgument()))));
                else if (mode == 4) Start(LovePlusLoverFreeTimeRequest.ForDate(c.RequireLastArgument(), date, dateType));
                else if (mode == 7) Start(LovePlusLoverFreeTimeRequest.ForPlayerRoom(c.RequireLastArgument(), date, inventory));
                else if (mode == 8) Start(LovePlusLoverFreeTimeRequest.ForGirlRoom(c.RequireLastArgument(), date));
                else throw new NotSupportedException("Free-time mode " + mode + " needs its original startup owners.");
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }

        public void ConfigureCallingDate(NativeCommandRegistry commands, Func<short> readGlobalDateHunger)
        {
            if (commands == null || readGlobalDateHunger == null) throw new ArgumentNullException();
            var validate = ConfigureQueries(commands);
            commands.Register(525, c =>
            {
                validate(c);
                if (c.Arguments.Count < 2) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                var mode = unchecked((byte)c.RequireArgument(c.Arguments.Count - 2));
                if (mode != 11) throw new NotSupportedException("Calling Date requires original free-time mode11.");
                Start(LovePlusLoverFreeTimeRequest.ForCallingDate(c.RequireLastArgument(), readGlobalDateHunger()));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }

        private Action<NativeCommandContext> ConfigureQueries(NativeCommandRegistry commands)
        {
            ScenarioRuntime boundRuntime = null;
            var boundProcess = process;
            LovePlusLoverDateStageContext boundStage = null;
            void Validate(NativeCommandContext c)
            {
                if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFreeTimeSession));
                if (boundRuntime == null)
                {
                    boundRuntime = c.Runtime;
                    boundStage = c.Runtime.LoverDateStageContext;
                    boundProcess ??= LovePlusFreeTimeAcknowledgementCommands.Process(c.Runtime);
                }
                if (!ReferenceEquals(boundRuntime, c.Runtime))
                    throw new InvalidOperationException("Free-time commands belong to another VM.");
                var current = LovePlusFreeTimeAcknowledgementCommands.Process(c.Runtime);
                if (!ReferenceEquals(boundProcess, current) || !ReferenceEquals(boundStage, c.Runtime.LoverDateStageContext))
                    throw new InvalidOperationException("Free-time commands belong to a retired Process or Date stage.");
                if (current != null) BindProcess(current);
            }
            commands.Register(526, c => { Validate(c); return ScenarioCommandResult.Completed(EnsureTask().State); }, replace: true);
            commands.Register(527, c => { Validate(c); return ScenarioCommandResult.Completed(EnsureTask().State); }, replace: true);
            commands.Register(530, c => { Validate(c); return ScenarioCommandResult.Completed(EnsureTask().Mode); }, replace: true);
            commands.Register(532, c => { Validate(c); return ScenarioCommandResult.Completed(EnsureTask().EndType); }, replace: true);
            commands.Register(531, c => { Validate(c); EnsureTask().ClearEndRequest(); End(); return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
            foreach (var native in new uint[] { 528, 529 })
                commands.Register(native, c =>
                {
                    Validate(c); EnsureTask().Acknowledge();
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
            return Validate;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            End();
            process?.UnbindFreeTimePresentation(this);
        }
    }
}
