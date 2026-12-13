using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Explicit presentation host for scene+110/+7c RenewalSkinshipProcess.
    /// Construct only when a real interaction presentation is available. The
    /// caller must use the same transaction for scenario and relationship state.
    /// Merely receiving native1134 is not the native56034c entry transition.
    /// </summary>
    public sealed partial class LovePlusLoverSkinshipHost : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusRelationshipState friend;
        private readonly Func<int> background;
        private readonly Action<string> presentProgress;
        private string requestId;
        private bool entered;
        private bool acceptedInput;
        private uint nativeResult;
        private Action<LovePlusRenewalSkinshipRequest> presentNativeKiss;
        private Action<uint> presentNativeKissInterlude;
        private ScenarioRuntime nativeKissRuntime;
        private bool interludeOwnsResult;
        private bool nativeStageRequested;
        internal uint NativeStageResult { get; private set; }
        private LovePlusRenewalSkinshipStage stage;
        private Action<LovePlusRenewalSkinshipRequest> presentRenewal;
        private ScenarioAsyncTicket resultTicket;
        private bool disposed;

        public LovePlusLoverSkinshipHost(ScenarioGameState state, LovePlusLoverModeState lover,
            Func<int> background, Action<string> presentProgress)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.background = background ?? throw new ArgumentNullException(nameof(background));
            this.presentProgress = presentProgress ?? throw new ArgumentNullException(nameof(presentProgress));
            if (!lover.IsActive) throw new InvalidOperationException("Skinship requires the live active relationship.");
        }

        /// <summary>The declaration's first kiss still owns the Friend record; coda has not created a Lover.</summary>
        public LovePlusLoverSkinshipHost(ScenarioGameState state, LovePlusRelationshipState friend,
            Func<int> background, Action<string> presentProgress)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.friend = friend ?? throw new ArgumentNullException(nameof(friend));
            this.background = background ?? throw new ArgumentNullException(nameof(background));
            this.presentProgress = presentProgress ?? throw new ArgumentNullException(nameof(presentProgress));
        }

        public int GirlId => friend != null ? checked((int)friend.GirlSelector) : lover.GirlId;
        public int CharacterType => friend?.CharacterType ?? lover.CharacterType.Value;

        private Func<byte> interludeEventKind;

        public void ConfigureInterludeEventKind(Func<byte> readEventKind)
        {
            ThrowIfDisposed();
            if (requestId != null && nativeResult == 0)
                throw new InvalidOperationException("Cannot replace an active interaction's event owner.");
            interludeEventKind = readEventKind ?? throw new ArgumentNullException(nameof(readEventKind));
        }

        public LovePlusRenewalInterludeRules.Voice? SelectInterlude(int command, int highestMode, int chainCount)
        {
            ThrowIfDisposed();
            var eventKind = Tutorial ? 7 : interludeEventKind?.Invoke() ??
                throw new InvalidOperationException("Ordinary interlude requires its live scene's event owner.");
            var contexts = new[] { 3, -1, 2, 1, 3, 2, -1, 1, 3, 2, 1, -1 };
            return LovePlusRenewalInterludeRules.Select(command, contexts[GirlId * 4 + CharacterType],
                TotalResult, TouchLevel, Hearts, highestMode, chainCount, ShortKiss.Enabled, eventKind);
        }

        private Func<LovePlusRenewalOrdinaryContext> ordinaryContext;
        private LovePlusRenewalOrdinaryContext touchEnvironment;
        public LovePlusRenewalOrdinaryContext OrdinaryContext { get; private set; }
        public int OrdinaryEnvironmentClass { get; private set; }
        public int CapturedKissBackground { get; private set; } = -1;
        public int TouchScore { get; private set; }
        public int TotalResult { get; private set; }
        public int TouchLevel { get; private set; }
        private bool touchHardFailure;
        private int savedTouchScore;
        private int? preparedTouchBudget;
        private bool resetValuesOnEntry;
        public void CaptureTouchResult(LovePlusRenewalTouchState value)
        {
            TouchScore = value.Score; TouchLevel = value.Level;
            touchHardFailure = value.HardFailure; savedTouchScore = value.SavedScore;
        }
        public void FinishTouchPresentation()
        {
            if (savedTouchScore > 0) TouchScore = savedTouchScore;
            savedTouchScore = 0;
        }

        // 56ef64 prepares the same controller that will enter 56d5e0.
        public int PrepareNativeTouch(LovePlusScriptGlobalInputs globals)
        {
            var carry = globals.StandbyPhotography == 0 &&
                (globals.DatePresent == true || nativeKissRuntime?.ScriptAppointments?.DraftKind == 2);
            return PrepareNativeTouch(carry);
        }

        public int PrepareNativeTouch(bool carry)
        {
            ThrowIfDisposed();
            CancelPendingInteraction();
            var row = Tutorial ? 0 : 4 - RelationshipStage;
            var baseScore = (int)LovePlusRenewalParameters.At(0x220 + row * 4);
            var budget = (int)LovePlusRenewalParameters.At(0x20c + row * 4);
            preparedTouchBudget = budget;
            var reset = resetValuesOnEntry;
            resetValuesOnEntry = false;
            if (!carry || reset) Hearts = 0;
            TouchScore = carry ? Math.Max(reset ? 0 : TouchScore, baseScore) : baseScore;
            TouchLevel = LovePlusRenewalTouchState.LevelForScore(TouchScore);
            savedTouchScore = 0;
            touchHardFailure = false;
            return budget;
        }

        public LovePlusRenewalTouchOwner CreateTouchOwner(LovePlusRenewalVoiceCatalog voices, uint conditionFlags)
        {
            var owner = new LovePlusRenewalTouchOwner(GirlId, CharacterType, Tutorial ? 0 : RelationshipStage,
                Tutorial, voices, conditionFlags);
            if (preparedTouchBudget.HasValue)
            {
                owner.LoadPreparedEntry(TouchScore, preparedTouchBudget.Value);
                preparedTouchBudget = null;
            }
            if (nativeStageRequested) owner.ResetEntryLevel();
            return owner;
        }

        public int TakeRomanticEntryHearts()
        {
            // 56c7e4 clears +1ac while converting carried +244 hearts into its gauge.
            if (resetValuesOnEntry) Hearts = 0;
            resetValuesOnEntry = false;
            TouchScore = 0;
            return Hearts;
        }

        internal void RequestNativeValueReset() => resetValuesOnEntry = true;
        public void PrepareKissPresentation() => Hearts = Tutorial ? 1 : Math.Min(5, Hearts);
        public void SetTotalWithoutKiss() => TotalResult = 3;
        public void BindNativeKissPresentation(ScenarioRuntime runtime,
            Action<LovePlusRenewalSkinshipRequest> progress, Action<uint> interlude)
        {
            ThrowIfDisposed();
            nativeKissRuntime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            presentNativeKiss = progress ?? throw new ArgumentNullException(nameof(progress));
            presentNativeKissInterlude = interlude ?? throw new ArgumentNullException(nameof(interlude));
        }

        internal bool OwnsNativeKissCommands(ScenarioRuntime runtime) => !disposed &&
            ReferenceEquals(runtime.GameState, state) && (nativeKissRuntime == null || ReferenceEquals(nativeKissRuntime, runtime));

        internal void RequestNativeStage(LovePlusRenewalSkinshipStage requestedStage)
        {
            ThrowIfDisposed();
            if (requestId != null) CancelPendingInteraction();
            RequestStage(requestedStage, presentNativeKiss ?? presentRenewal, native: true);
        }

        internal void RequestNativeKissInterlude(uint command)
        {
            ThrowIfDisposed();
            if (requestId != null && !entered) CancelPendingInteraction();
            interludeOwnsResult = true;
            NativeStageResult = 0;
            if (presentNativeKissInterlude != null) presentNativeKissInterlude(command);
            else if (command == 1151) PrepareNativeTouch(carry: false);
        }

        public bool OwnsProgress(string id) => !disposed && requestId != null && requestId == id;
        public bool IsNativeStage(string id) => OwnsProgress(id) && nativeStageRequested;

        public void PublishNativeStageResult(string id, uint result)
        {
            RequireRequest(id);
            if (!entered || result is < 1 or > 3)
                throw new InvalidOperationException("The active interaction does not own this stage result.");
            if (!interludeOwnsResult) NativeStageResult = result;
        }

        public void PublishNativeKissInterludeResult() => NativeStageResult = 2;
        public LovePlusRenewalShortKissState ShortKiss { get; } = new LovePlusRenewalShortKissState();
        public event Action ShortKissModelResetRequested;
        internal static ScenarioCommandResult ExecuteShortKissWithoutController(NativeCommandContext context)
        {
            var count = context.Arguments.Count;
            if (count is < 1 or > 2) return ScenarioCommandResult.Completed((uint)count);
            var process = LovePlusScriptProcessCommands.GetProcess(context.Runtime);
            return ScenarioCommandResult.Completed(process?.HasInteractionOwner == true ? 0 : (uint)count);
        }

        public void BindShortKissCommand(NativeCommandRegistry commands, Func<byte> eventKind, Func<int> resolvedBackground)
        {
            if (commands == null || eventKind == null || resolvedBackground == null) throw new ArgumentNullException();
            commands.Register(1161, context =>
            {
                var arguments = context.Arguments;
                if (arguments.Count is < 1 or > 2) return ScenarioCommandResult.Completed((uint)arguments.Count);
                if (!ReferenceEquals(context.GameState, state) ||
                    context.Runtime.LoverSkinshipHost != null && !ReferenceEquals(context.Runtime.LoverSkinshipHost, this))
                    throw new InvalidOperationException("The short kiss controller belongs to another scene.");
                SetShortKiss(context.RequireLastArgument() == 1, eventKind(),
                    arguments.Count == 2 ? unchecked((int)arguments[0]) : -1, resolvedBackground());
                return ScenarioCommandResult.Completed(1);
            }, replace: true);
        }

        public void SetShortKiss(bool enabled, byte sceneKind, int cameraGirl, int resolvedBackground)
        {
            ThrowIfDisposed();
            var hearts = Hearts;
            var gauge = RomanticGauge;
            var resetModel = ShortKiss.Configure(enabled, sceneKind, cameraGirl, resolvedBackground, ref hearts, ref gauge);
            if (enabled) CapturedKissBackground = ShortKiss.Background;
            Hearts = hearts;
            RomanticGauge = gauge;
            if (resetModel) ShortKissModelResetRequested?.Invoke();
        }
        public int Hearts { get; private set; }
        public float RomanticGauge { get; private set; }
        public int RelationshipStage => LovePlusGirlFeelingRules.Level(CharacterType, friend?.Feeling ?? lover.Feeling.Value);
        public void ConfigureOrdinaryContext(Func<LovePlusRenewalOrdinaryContext> provider)
        {
            ThrowIfDisposed();
            if (requestId != null && nativeResult == 0) throw new InvalidOperationException("Interaction is active.");
            ordinaryContext = provider ?? throw new ArgumentNullException(nameof(provider));
        }
        public LovePlusRenewalOrdinaryContext CaptureOrdinaryContext()
        {
            if (Tutorial) throw new InvalidOperationException("Tutorial does not own ordinary scene inputs.");
            var current = ordinaryContext?.Invoke() ?? throw new NotSupportedException("Ordinary renewal scene inputs have not been bound.");
            //56d5e0 captures+194/+195 at Touch entry.56b3c0 keeps those
            //while reading current hour, ability and Feeling at the kiss gate.
            if (stage == LovePlusRenewalSkinshipStage.Touch) touchEnvironment = current;
            OrdinaryContext = touchEnvironment == null ? current : current.WithCapturedEnvironment(touchEnvironment);
            return OrdinaryContext;
        }
        public void CaptureOrdinaryEnvironment(int value) => OrdinaryEnvironmentClass = value;
        public void CaptureTouchScore(int score) => TouchScore = score;
        public void CaptureRomanticResult(int hearts, float gauge) { Hearts = hearts; RomanticGauge = gauge; }
        public void ApplyFeelingDelta(string id, int delta)
        {
            RequireRequest(id);
            if (!entered || Tutorial || nativeResult != 0) throw new InvalidOperationException("Ordinary interaction does not own this feeling transition.");
            if (friend != null) friend.AddFeeling(delta);
            else lover.ApplyDateFeelingDelta(delta);
        }

        public LovePlusLoverModeState Lover => lover;
        public bool Tutorial { get; private set; }
        public int TutorialTouchResult { get; set; }
        public int TutorialKissResult { get; set; }
        public int PersonEyes { get; set; }
        public bool InterruptEnabled { get; private set; }
        public event Action<bool> InterruptChanged;
        public void SetInterruptEnabled(bool enabled)
        {
            ThrowIfDisposed();
            if (InterruptEnabled == enabled) return;
            InterruptEnabled = enabled;
            InterruptChanged?.Invoke(enabled);
        }

        internal void ReinitializeInterrupt()
        {
            ThrowIfDisposed();
            InterruptEnabled = true;
            InterruptChanged?.Invoke(true);
        }

        // Narrow tutorial path of Scene3f08b0. The caller supplies an actual
        // model hit during an interruptible dialogue, after asset readiness.
        // Native57a5d0 is a resource-readiness gate, not a random success roll.
        public bool TryAcceptTutorialInterrupt(bool pressed, byte hitRegion,
            bool dialoguePending, bool resourcesReady)
        {
            ThrowIfDisposed();
            if (!Tutorial || !InterruptEnabled || !pressed || hitRegion == 0 || !dialoguePending || !resourcesReady ||
                !LovePlusRenewalCollisionCatalog.IsEnabled(hitRegion, LovePlusRenewalSkinshipStage.Touch)) return false;
            var accepted = PersonEyes < 4;
            if (!accepted) state.WriteGlobal(4, 1);
            state.WriteGlobal(3, accepted ? 0u : 1u);
            return true;
        }

        public LovePlusRenewalTutorialUiState TutorialUi { get; private set; }
        public event Action<bool> TutorialChanged;
        public void SetTutorial(bool value)
        {
            ThrowIfDisposed();
            TutorialUi?.Dispose();
            TutorialUi = value ? new LovePlusRenewalTutorialUiState() : null;
            Tutorial = value;
            TutorialChanged?.Invoke(value);
        }

        public bool ProgressRequested => requestId != null;
        public bool ProgressEntered => entered;
        public uint NativeResult => nativeResult;
        public LovePlusRenewalSkinshipStage Stage => stage;
        public ScenarioAsyncTicket ResultTicket => resultTicket;
        public event Action<ScenarioAsyncTicket, uint> ResultReady;
        //56b3c0 case2 calls3f1700 after attempt/chain totals, including
        //environment-forced result3. The owning live scene supplies its clock.
        public event Action KissCompletionHistoryRequested;

        public void ConfigureRenewalPresentation(Action<LovePlusRenewalSkinshipRequest> presenter)
        {
            ThrowIfDisposed();
            // DatePlay retains the completed request for native result queries
            // while replacing its stage VM/presenter. A nonzero published result
            // has released input ownership; do not clear its result/history here.
            if (requestId != null && nativeResult == 0)
                throw new InvalidOperationException("Cannot replace an active interaction presenter.");
            presentRenewal = presenter ?? throw new ArgumentNullException(nameof(presenter));
        }

        // Native1151 -> 57a900 -> message29/payload1. No interaction statistic.
        public void Prepare()
        {
            ThrowIfDisposed();
            if (requestId != null && nativeResult == 0)
                throw new InvalidOperationException("A skinship interaction is still active.");
            requestId = null;
            entered = false;
            acceptedInput = false;
            nativeResult = 0;
            interludeOwnsResult = false;
            NativeStageResult = 0;
            resultTicket = null;
        }

        // Native1134 -> 57a804 -> message29/payload2. Rendering acknowledges
        // its first active tick through EnterProgress, which is 56d5e0 state0.
        public string RequestProgress()
        {
            return RequestStage(LovePlusRenewalSkinshipStage.Touch);
        }

        public string RequestStage(LovePlusRenewalSkinshipStage requestedStage) => RequestStage(requestedStage, presentRenewal);

        private string RequestStage(LovePlusRenewalSkinshipStage requestedStage,
            Action<LovePlusRenewalSkinshipRequest> present, bool native = false)
        {
            ThrowIfDisposed();
            if (friend != null && (requestedStage != LovePlusRenewalSkinshipStage.Kiss || !ShortKiss.Enabled))
                throw new NotSupportedException("The Friend declaration owner supports its explicit short kiss only.");
            if (requestedStage != LovePlusRenewalSkinshipStage.Touch &&
                requestedStage != LovePlusRenewalSkinshipStage.Romantic && requestedStage != LovePlusRenewalSkinshipStage.Kiss)
                throw new ArgumentOutOfRangeException(nameof(requestedStage));
            if (requestId != null && nativeResult == 0)
            {
                if (stage != requestedStage) throw new InvalidOperationException("The previous interaction stage is still active.");
                return requestId;
            }
            if (requestedStage != LovePlusRenewalSkinshipStage.Touch && present == null)
                throw new NotSupportedException("A renewal romantic/kiss presentation has not been bound.");
            // Validate known history before presenting. Missing old totals are
            // retained as unknown; entry records only their observed increment.
            if (requestedStage == LovePlusRenewalSkinshipStage.Touch)
                LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out _);
            requestId = Guid.NewGuid().ToString("N");
            entered = false;
            acceptedInput = false;
            nativeResult = 0;
            interludeOwnsResult = false;
            nativeStageRequested = native;
            NativeStageResult = 0;
            stage = requestedStage;
            resultTicket = null;
            try
            {
                if (present != null) present(new LovePlusRenewalSkinshipRequest(requestId, stage));
                else presentProgress(requestId);
            }
            catch
            {
                // A presenter that fails before its first tick has not created
                // the original state2 entry. Permit an explicit retry.
                if (!entered) requestId = null;
                throw;
            }
            return requestId;
        }

        public void EnterProgress(string id)
        {
            RequireRequest(id);
            if (entered) return;
            if (stage == LovePlusRenewalSkinshipStage.Touch)
            {
                CapturedKissBackground = background();
                if (friend != null) throw new NotSupportedException("Friend declaration owns a short kiss, not ordinary Touch entry.");
                LovePlusLoverActivityStatistics.RecordSkinshipStart(state, lover, CapturedKissBackground);
            }
            entered = true;
        }

        public void AddKissFriendship(string id, int delta)
        {
            RequireRequest(id);
            if (!entered || stage != LovePlusRenewalSkinshipStage.Kiss || nativeResult != 0)
                throw new InvalidOperationException("Kiss does not own this relationship transition.");
            if (friend != null) friend.AddFriendship(delta);
            else lover.AddFriendshipDelta(delta);
        }

        public void RecordKissAttempts(string id, int attempts)
        {
            RequireRequest(id);
            if (!entered || stage != LovePlusRenewalSkinshipStage.Kiss || nativeResult != 0)
                throw new InvalidOperationException("Kiss does not own these statistics.");
            LovePlusRenewalKissStatistics.RecordAttempts(state, attempts);
        }

        public void RecordKissStarted(string id)
        {
            RequireRequest(id);
            if (!entered || stage != LovePlusRenewalSkinshipStage.Kiss || nativeResult != 0)
                throw new InvalidOperationException("Kiss does not own this entry counter.");
            LovePlusKissSessionCounters.RecordStarted(state);
        }

        public void RecordKissChainResult(string id, int chainCount, int highestMode, int attempts)
        {
            RequireRequest(id);
            if (!entered || stage != LovePlusRenewalSkinshipStage.Kiss || nativeResult != 0)
                throw new InvalidOperationException("Kiss does not own these chain statistics.");
            LovePlusRenewalKissStatistics.RecordChainResult(state, chainCount, highestMode);
            KissCompletionHistoryRequested?.Invoke();
            if (attempts >= 100) state.WriteBitFlag(0x4000022, 1);
            if (ShortKiss.Enabled)
            {
                var hearts = Hearts;
                var gauge = RomanticGauge;
                ShortKiss.Restore(ref hearts, ref gauge);
                Hearts = hearts;
                RomanticGauge = gauge;
            }
            else { Hearts = 0; RomanticGauge = 0; } //56b3c0 state2
        }

        // Accepted input means the native input layer emitted an attempt. The
        // stage owner still evaluates cues, time, context, voice and exit gates.
        public void RecordAcceptedInput(string id)
        {
            RequireRequest(id);
            if (!entered || nativeResult != 0) throw new InvalidOperationException("Interaction input is not active.");
            acceptedInput = true;
        }

        //56b3c0 result2 means its final voice/lifecycle completed. A
        //zero-heart entry reaches that boundary without a physical attempt.
        //Accept that result only from a finished real owner, not from a caller
        //passing a successful-looking integer to the general completion API.
        public void CompleteKissProgress(string id, LovePlusRenewalTutorialKissSession owner)
        {
            RequireRequest(id);
            if (stage != LovePlusRenewalSkinshipStage.Kiss || owner == null || !owner.Completed ||
                owner.IsTutorial != Tutorial || owner.IsShort != ShortKiss.Enabled || (owner.AttemptCount > 0) != acceptedInput)
                throw new InvalidOperationException("The completed kiss owner does not match this active interaction.");
            CompleteProgressCore(id, owner.Result, owner.Result == 2);
        }

        public void CompleteProgress(string id, uint result) => CompleteProgressCore(id, result, false);

        public void CompleteRomanticProgress(string id, LovePlusRenewalTutorialRomanticSession owner)
        {
            RequireRequest(id);
            if (stage != LovePlusRenewalSkinshipStage.Romantic || owner?.Completed != true ||
                owner.Kisses != Hearts || owner.Gauge != RomanticGauge)
                throw new InvalidOperationException("The completed Romantic round does not match this interaction.");
            CompleteProgressCore(id, owner.Result, true);
        }

        public void CompletePracticeTouchProgress(string id, LovePlusRenewalTouchOwner owner)
        {
            if (Tutorial || stage != LovePlusRenewalSkinshipStage.Touch ||
                owner?.FilledForPractice != true || !owner.IsComplete || owner.Result != 2 || owner.Score != TouchScore)
                throw new InvalidOperationException("The completed practice touch does not match this active interaction.");
            CompleteProgressCore(id, owner.Result, true);
        }

        public void CompletePracticeRomanticProgress(string id, LovePlusRenewalOrdinaryRomanticSession owner)
        {
            if (Tutorial || stage != LovePlusRenewalSkinshipStage.Romantic ||
                owner?.FilledForPractice != true || !owner.Completed || owner.Result != 2 ||
                owner.Kisses != LovePlusRenewalTutorialRomanticSession.MaxKisses ||
                owner.Kisses != Hearts || owner.Gauge != RomanticGauge)
                throw new InvalidOperationException("The completed practice Romantic round does not match this interaction.");
            CompleteProgressCore(id, owner.Result, true);
        }

        private void CompleteProgressCore(string id, uint result, bool completedOwner)
        {
            RequireRequest(id);
            if (!entered) throw new InvalidOperationException("An unpresented interaction cannot complete.");
            if (result < 1 || result > 3) throw new ArgumentOutOfRangeException(nameof(result));
            if (nativeResult != 0)
            {
                if (nativeResult != result) throw new InvalidOperationException("The original stage result has already been published.");
                return;
            }
            if (result != 1 && !acceptedInput && !completedOwner)
                throw new InvalidOperationException("A successful interaction requires real accepted player input.");
            if (stage == LovePlusRenewalSkinshipStage.Romantic && result == 2)
                LovePlusRenewalRomanticStatistics.RecordSuccess(state, GirlId);
            TotalResult = stage == LovePlusRenewalSkinshipStage.Touch ? (result == 1 && touchHardFailure ? 1 : 0)
                : stage == LovePlusRenewalSkinshipStage.Romantic ? (result == 1 ? 2 : 0)
                : result == 3 ? 0 : 4;
            nativeResult = result;
            if (!interludeOwnsResult) NativeStageResult = result;
            ResultReady?.Invoke(resultTicket, result);
        }

        // The original scripts poll +12b (e.g. p091 object1 L_0ed4). Yield
        // the portable VM while that byte is zero instead of burning its
        // instruction budget or returning a fabricated successful result.
        public ScenarioCommandResult ReadResult(LovePlusRenewalSkinshipStage requestedStage)
        {
            ThrowIfDisposed();
            if (requestId == null || stage != requestedStage)
                throw new InvalidOperationException("The script queried an interaction stage that was not started.");
            if (nativeResult != 0) return ScenarioCommandResult.Completed(nativeResult);
            if (resultTicket == null)
                resultTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Touch, (uint)stage, "renewal-" + stage);
            return ScenarioCommandResult.Suspended(resultTicket);
        }

        // A cancellation before EnterProgress writes nothing. Once entered,
        // original56034c has already counted the interaction, even on failure.
        public void Close(string id)
        {
            RequireRequest(id);
            CancelPendingInteraction();
        }

        // Scene teardown invalidates callbacks without publishing a result or
        // rolling back statistics already owned by the enclosing checkpoint.
        internal void CancelPendingInteraction()
        {
            requestId = null;
            entered = false;
            acceptedInput = false;
            resultTicket = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CancelPendingInteraction();
            NativeFeedbackVisibilityChanged?.Invoke(false);
            NativeFeedbackVisibilityChanged = null;
            NativeHeartBowlVisibilityChanged = null;
            NativeFeedbackVisible = false;
            TutorialUi?.Dispose();
            TutorialUi = null;
            Tutorial = false;
            InterruptEnabled = false;
            ShortKissModelResetRequested = null;
            TutorialChanged = null;
            InterruptChanged = null;
            ResultReady = null;
            KissCompletionHistoryRequested = null;
            interludeEventKind = null;
            presentNativeKiss = null;
            presentNativeKissInterlude = null;
            nativeKissRuntime = null;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverSkinshipHost));
        }

        private void RequireRequest(string id)
        {
            ThrowIfDisposed();
            if (requestId == null || id != requestId)
                throw new InvalidOperationException("The skinship presentation does not own this request.");
        }
    }
}
