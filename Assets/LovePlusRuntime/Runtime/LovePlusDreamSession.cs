using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Presentation boundary for original DreamSequence layouts.</summary>
    public interface ILovePlusDreamPresentation
    {
        bool IsBusy { get; }
        void Start();
        void Next();
        void Wakeup();
        void SetAction(int selector, uint durationMilliseconds);
        void SetEye(int expression);
        void SetMouth(int expression);
        void SetMouthPlaying(bool enabled);
        void SetTouchHint(bool enabled, float x, float y);
        void ClearHint();
    }

    public interface ILovePlusDreamInteractionPresentation : ILovePlusDreamPresentation
    {
        void MoveTo(float x, float y, int frames);
        void ChangeOther(int selector);
        void ResetPosition();
        void SetWipeEnabled(bool enabled);
        void SetWipeProgress(float squaredDistance);
        void SetPointerPosition(float x, float y);
        void PlayInputAccepted();
        void SetInputType(int type);
    }

    public interface ILovePlusDreamProfilePresentation : ILovePlusDreamInteractionPresentation
    {
        bool SwipeRequested { get; }
        void SetPointerPressed(bool pressed);
        void ResetPointerInput();
        void SetEye(int expression, int slot);
        void SetMouth(int expression, int slot);
        void SetMouthPlaying(bool enabled, int slot);
        void SetHeartPanelState(IReadOnlyList<int> values, int selected, int feedbackFrames);
    }

    public interface ILovePlusDreamInputPresentation
    {
        bool IsInputFeedbackPlaying { get; }
        void SetTouchLayoutActive(bool active);
    }

    public interface ILovePlusDreamSpeechPresentation
    {
        void SetSpeechInputActive(bool active);
    }

    public interface ILovePlusDreamCommandPresentation
    {
        bool IsNextStageReady { get; }
        bool IsWakingUp { get; }
        int MovementState { get; }
        bool IsActionComplete(int selector);
        void SetMouthShape(int slot, int shape);
    }

    /// <summary>
    /// Dream command state, independent of Unity input and the persistent story.
    /// code.bin 37ee80 dispatches the shared ABI into sixty profile vtables.
    /// Arguments are in Scenario IR order (opposite the original VM stack).
    /// Native metadata bounds actions, slots and subclass-specific selectors.
    /// </summary>
    public sealed class LovePlusDreamSession : IScenarioTicketCompletionSource, IDisposable
    {
        public const ulong ManakaWeddingToken = 0x14002a0000000000UL;
        public const ulong ManakaOilToken = 0x14002a0064000000UL;
        public const ulong RinkoCatToken = 0x0b00560320000000UL;
        private const ulong RinkoLastLeafToken = 0x0b002a0320000000UL;
        public const ulong NeneBathToken = 0x01002a01f4000000UL;
        public const ulong NeneTaishoToken = 0x0100560064000000UL;
        public static bool SupportsToken(ulong token) => LovePlusDreamProfile.All.ContainsKey(token);
        public const ulong ManakaHeartToken = 0x14002a01f4000000UL;
        public const int SpeechDictionaryCount = 77;
        public const int WeddingVowSpeechIndex = 2;
        public const string WeddingVow = "ゼッタイウワキハシマセン";

        private readonly ILovePlusDreamPresentation presentation;
        private readonly Func<bool> isScreenFading;
        private readonly Dictionary<long, double> deadlines = new Dictionary<long, double>();
        private readonly Dictionary<long, (uint Command, int Selector)> presentationWaits = new();
        private readonly HashSet<long> barriers = new HashSet<long>();
        private readonly HashSet<uint> pendingCommands = new HashSet<uint>();
        private ScenarioAsyncTicket inputFeedbackWait;
        private ScenarioAsyncTicket registeredFadeWait;
        private double elapsed;
        private int speechPollsRemaining;
        private int? speechResult;
        private bool disposed;
        private bool hasTouch;
        private bool voicePlaying;
        private int voiceShape = -1;
        // 37c290 / 38d414 / 3793b8, separate from the ordinary speech slots.
        private int leafFramesRemaining, leafMouthFrame;
        private bool pointerDown, hasSegment, hasAcceleration, hasOrientation, textQueryObserved;
        private float previousX, previousY, wipeDistance;
        private float accelerationX, accelerationY, accelerationZ, previousAccelerationX, previousAccelerationY, previousAccelerationZ;
        private float orientationX, baselineX, accelerationThreshold;
        private int accelerationWindow, accelerationLower, accelerationUpper, accelerationFrames, accelerationHits;
        private int shakeDirection = 5, shakeChanges, shakeFrames;
        private double frameRemainder;
        private uint microphoneLevel;
        private bool omiaiTouchResult, omiaiTouchPhase;
        private int omiaiTouchCooldown;
        private readonly LovePlusDreamProfile profile;
        private readonly Random random;
        private readonly int[] heartValues = new int[9], heartPrevious = new int[9];
        private int heartState, heartPart = -1, heartSelected = -1, heartFeedback, heartRounds, heartPositive;
        private readonly HashSet<int> activeMouthSlots = new HashSet<int>();
        private readonly struct ObservedInteractionRegion
        {
            public readonly float MinX, MaxX, MinY, MaxY;
            public readonly double ObservedAt;

            public ObservedInteractionRegion(float minX, float maxX, float minY, float maxY, double observedAt)
            {
                MinX = minX;
                MaxX = maxX;
                MinY = minY;
                MaxY = maxY;
                ObservedAt = observedAt;
            }
        }
        private readonly List<ObservedInteractionRegion> observedRegions = new List<ObservedInteractionRegion>();
        private const double ObservedRegionLifetimeSeconds = 0.35;
        private const float NativeHalfWidth = 320f;
        private const float NativeHalfHeight = 160f;
        private const float EdgeZoneThresholdX = 292f;
        private const float EdgeZoneThresholdY = 132f;
        /// <summary>
        /// Optional outward hit-test margin (in native 640x320 pixels) applied only to touch/wipe
        /// regions that sit against the native canvas edges so mobile fingers near screen bezels
        /// do not miss narrow edge targets (e.g. peas, audio player, earlobe).
        /// </summary>
        public float EdgeTouchPadding { get; set; }
        public IReadOnlyList<int> HeartValues => Array.AsReadOnly(heartValues);
        public bool SwipeRequested => (presentation as ILovePlusDreamProfilePresentation)?.SwipeRequested == true;
        public bool HeartInputRequested => Token == ManakaHeartToken && heartState == 2;
        public int HeartRounds => heartRounds;
        public int QuerySourceOffset { get; private set; } = -1;
        public ulong QuerySiteToken { get; private set; }
        public int QueryContextStage { get; private set; }
        private bool lastQueryWasMicrophone;
        public bool CanRetryTextInput => SpeechListening && textQueryObserved && lastQueryWasMicrophone &&
            microphoneLevel == 0 && !MicrophoneInputRequested;
        public void RequestTextInputAgain()
        {
            ThrowIfDisposed();
            if (!CanRetryTextInput) throw new InvalidOperationException("No active quiet microphone query.");
            TextInputAttempt++;
            MicrophoneInputRequested = true;
        }
        private bool MicrophoneResultOverride => Token == 0x1400560000000000UL || Token == 0x01005601f4000000UL;
        public ulong Token { get; }
        public bool WipeEnabled { get; private set; }
        public bool ShakeEnabled { get; private set; }
        public bool AccelerationEnabled { get; private set; }
        public bool AccelerationAcceptsTouch => AccelerationEnabled && Token == RinkoCatToken;
        public int AccelerationHits => accelerationHits;
        public int AccelerationFrames => accelerationFrames;
        public int InputType { get; private set; }
        public bool SpeechResultRequested { get; private set; }
        public bool MicrophoneInputRequested { get; private set; }
        public int TextInputAttempt { get; private set; }
        public int MicrophoneAttempt => TextInputAttempt;
        /// <summary>Native 473 clears the queued HINT text and dismisses its window (37a848).</summary>
        public event Action HintsCleared;
        public float WipeSquaredDistance => wipeDistance;
        private ILovePlusDreamInteractionPresentation Interaction => presentation as ILovePlusDreamInteractionPresentation ??
            throw new NotSupportedException("Dream presentation does not implement interaction animation.");

        public LovePlusDreamSession(ulong token, ILovePlusDreamPresentation presentation, int? randomSeed = null,
            Func<bool> isScreenFading = null)
        {
            if (!SupportsToken(token))
                throw new NotSupportedException("Dream playback is not implemented for token " + token.ToString("x16") + ".");
            Token = token;
            profile = LovePlusDreamProfile.All[token];
            random = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
            for (var i = 0; i < 9; i++) heartValues[i] = 80 + random.Next(40);
            this.presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
            this.isScreenFading = isScreenFading;
        }

        public bool TouchEnabled { get; private set; }
        public float LastTouchX { get; private set; }
        public float LastTouchY { get; private set; }
        public bool HasTouch => hasTouch;
        public bool SpeechInitialized { get; private set; }
        public bool SpeechListening { get; private set; }
        public int SpeechAttempt { get; private set; }
        public bool AsrEnabled => SpeechInitialized;
        public bool AsrListening => SpeechListening;
        public int SpeechPollsRemaining => speechPollsRemaining;
        public bool EndCommandObserved { get; private set; }
        public bool MouthRequested { get; private set; }
        public bool IsBusy => !disposed && (presentation.IsBusy || HasPendingTimer());
        public IReadOnlyCollection<uint> PendingCommands => pendingCommands;

        /// <summary>
        /// Native 37900c combines the drStartMouth gate with voice activity
        /// (6db3d8). A dialogue awaiting a tap must not keep moving the mouth
        /// after its voice finishes. The host supplies actual audio activity.
        /// </summary>
        public void SetVoicePlaying(bool playing, int shape = -1)
        {
            ThrowIfDisposed();
            voicePlaying = playing;
            voiceShape = shape;
            UpdateMouthPlaying();
        }

        public void Advance(double deltaSeconds)
        {
            ThrowIfDisposed();
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            elapsed += deltaSeconds;
            frameRemainder += deltaSeconds * 60;
            var leafWasActive = leafFramesRemaining > 0;
            while (frameRemainder >= 1)
            {
                frameRemainder -= 1;
                if (leafFramesRemaining > 0)
                {
                    leafFramesRemaining--;
                    if (leafMouthFrame < 10) leafMouthFrame++;
                    else if (voicePlaying) leafMouthFrame = 0;
                }
                if (ShakeEnabled) shakeFrames++;
                AdvanceOmiaiTouch();
                if (AccelerationEnabled)
                {
                    if (hasAcceleration && (Math.Abs(accelerationX - previousAccelerationX) >= accelerationThreshold ||
                        Math.Abs(accelerationY - previousAccelerationY) >= accelerationThreshold ||
                        Math.Abs(accelerationZ - previousAccelerationZ) >= accelerationThreshold)) accelerationHits++;
                    accelerationFrames++;
                }
                previousAccelerationX = accelerationX;
                previousAccelerationY = accelerationY;
                previousAccelerationZ = accelerationZ;
            }
            if (leafWasActive) UpdateMouthPlaying();
        }

        /// <summary>
        /// Submit a new press in untransformed original BG coordinates. The host
        /// must invert its displayed BG transform first; screen pixels are not
        /// interchangeable with these coordinates (native 37c8c4).
        /// </summary>
        public void SubmitTouch(float x, float y)
        {
            ThrowIfDisposed();
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y))
                throw new ArgumentOutOfRangeException(nameof(x));
            if (!TouchEnabled) return;
            LastTouchX = x;
            LastTouchY = y;
            hasTouch = true;
        }

        /// <summary>
        /// Supply an actual recognizer result, or an explicitly labelled input
        /// adaptation. Original 37b964 returns this zero-based index plus one.
        /// Dictionary 891924[2] points at Shift-JIS 83079b (WeddingVow).
        /// No input remains pending, then follows the original timeout path.
        /// </summary>
        public void SubmitSpeechResult(int originalZeroBasedResult)
        {
            ThrowIfDisposed();
            if (originalZeroBasedResult < 0 || originalZeroBasedResult >= SpeechDictionaryCount)
                throw new ArgumentOutOfRangeException(nameof(originalZeroBasedResult));
            if (!SpeechListening) throw new InvalidOperationException("Dream speech input is not listening.");
            speechResult = originalZeroBasedResult;
            SpeechResultRequested = false;
        }

        public ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var id = (uint)context.Operation.function_id;
            if (id == 451 || id == 454)
            {
                QuerySiteToken = context.Runtime.CurrentScenarioObject.route.Key;
                QuerySourceOffset = context.Operation.source_offsets[0];
                if (Token == 0x0b00560258000000UL && !textQueryObserved)
                {
                    // Cheerleading's authored local[1] selects six different
                    // call-and-response groups at this same query instruction.
                    foreach (var local in context.Runtime.CaptureDebugSnapshot().locals)
                        if (local.slot == 1) QueryContextStage = unchecked((int)local.value);
                }
            }
            var result = Execute(id, context.Arguments);
            // DreamSequence has its own registration predicate, separate from 404518.
            context.RegistersSceneAsyncCommand = id is 439 or 442 or 443 or 444 or 446 or 447 or 449 or 461 or 469;
            // 37a44c polls the registered slice, including 6/7 through the
            // base screen predicate. An unregistered transition is unrelated.
            if (result.IsSuspended && isScreenFading != null)
                foreach (var registered in context.Runtime.RegisteredAsyncCommands)
                    if (registered is 6 or 7)
                    {
                        registeredFadeWait = result.Ticket;
                        break;
                    }
            return result;
        }

        public ScenarioCommandResult Execute(uint functionId, IReadOnlyList<uint> arguments)
        {
            ThrowIfDisposed();
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            var argumentCount = arguments.Count;
            var synchronousResult = ScenarioCommandResult.Completed((uint)argumentCount);
            if (((functionId >= 462 && functionId <= 464) || functionId == 450 ||
                functionId >= 470 && functionId <= 472) && !profile.HasCommand(functionId))
                throw new NotSupportedException("Dream " + Token.ToString("x16") + " has no command " + functionId + ".");
            switch (functionId)
            {
                case 439:
                    presentation.Next();
                    return WaitForPresentation(functionId, (uint)argumentCount);
                case 440:
                case 441:
                    Arity(arguments, 2, functionId);
                    var slot = unchecked((int)arguments[0]);
                    var expression = checked((int)arguments[1]);
                    if ((functionId == 440 ? profile.Eyes : profile.Mouths).Length == 0) return synchronousResult;
                    ValidateExpression(functionId, slot, expression);
                    if (presentation is ILovePlusDreamProfilePresentation multi)
                    {
                        if (functionId == 440) multi.SetEye(expression, slot);
                        else multi.SetMouth(expression, slot);
                    }
                    else if (slot == 0)
                    {
                        if (functionId == 440) presentation.SetEye(expression);
                        else presentation.SetMouth(expression);
                    }
                    else throw new NotSupportedException("Dream presentation lacks heroine slot " + slot + ".");
                    return synchronousResult;
                case 442:
                    presentation.Start();
                    if (Token == ManakaHeartToken) NotifyHeart();
                    return WaitForPresentation(functionId, (uint)argumentCount);
                case 443:
                    return WaitForPresentation(functionId, Token == ManakaHeartToken ? HeartJunction() :
                        Token == RinkoCatToken ? CatJunction() :
                        Token == 0x0b00560384000000UL || Token == 0x01005600c8000000UL ? AccelerationJunction() : 0u);
                case 444:
                    presentation.Wakeup();
                    return WaitForPresentation(functionId, (uint)argumentCount);
                case 445:
                    // The wedding vtable's 114 entry is 37defc: BX LR. Actual
                    // completion belongs to the script and DreamSequence owner.
                    EndCommandObserved = true;
                    return synchronousResult;
                case 446:
                    var selector = argumentCount == 0 ? 0 : checked((int)arguments[argumentCount - 1]);
                    if (selector != 0 && !SupportedAction(selector))
                        throw new NotSupportedException("Unverified dream action " + selector + ".");
                    // 37ee80: optional time argument or 60, then LSL #2.
                    var duration = unchecked((arguments.Count == 2 ? arguments[0] : 60u) << 2);
                    if (selector != 0) presentation.SetAction(selector, duration);
                    return WaitForPresentation(functionId, (uint)argumentCount, selector);
                case 447:
                    // 3e958c stores a clock deadline; presses must never shorten
                    // drWait. In touch loops, retain a press until checked below.
                    return ScenarioCommandResult.Suspended(CreateTimer(argumentCount == 0 ? 0 : arguments[argumentCount - 1]),
                        (uint)argumentCount, preserveNativeReturnValue: true);
                case 448:
                    Arity(arguments, 5, functionId);
                    // The native four-argument virtual ignores argument[0].
                    // Remaining stack values are center x/y, width/height.
                    return ScenarioCommandResult.Completed(CheckTouch(
                        unchecked((int)arguments[4]), unchecked((int)arguments[3]),
                        unchecked((int)arguments[2]), unchecked((int)arguments[1])) ? 1u : 0u);
                case 449:
                    Arity(arguments, 3, functionId);
                    Interaction.MoveTo(unchecked((int)arguments[1]), unchecked((int)arguments[0]), 20);
                    return WaitForPresentation(functionId, (uint)argumentCount);
                case 450:
                    Arity(arguments, 1, functionId);
                    var otherSelector = unchecked((int)arguments[0]);
                    if (!profile.HasOther(otherSelector)) throw new NotSupportedException("Unverified dream other selector " + otherSelector);
                    Interaction.ChangeOther(otherSelector);
                    return synchronousResult;
                case 451:
                    if (SpeechListening) RequestTextInput(true);
                    return ScenarioCommandResult.Completed(microphoneLevel);
                case 452:
                    SpeechInitialized = true;
                    return synchronousResult;
                case 453:
                    SpeechListening = true;
                    SpeechAttempt++;
                    speechPollsRemaining = 150; // 37a118 +360 = 0x96.
                    speechResult = null;
                    microphoneLevel = 0;
                    textQueryObserved = false;
                    SpeechResultRequested = MicrophoneInputRequested = false;
                    (presentation as ILovePlusDreamSpeechPresentation)?.SetSpeechInputActive(true);
                    return synchronousResult;
                case 454:
                    if (MicrophoneResultOverride)
                    {
                        if (SpeechListening) RequestTextInput(true);
                        return ScenarioCommandResult.Completed(microphoneLevel >= 20 ? 88u : 0u);
                    }
                    if (SpeechListening) RequestTextInput(false);
                    uint speechValue;
                    if (speechResult.HasValue) speechValue = checked((uint)speechResult.Value + 1);
                    else
                    {
                        // 37b964 decrements per query, not per wall-clock update.
                        if (speechPollsRemaining > 0) speechPollsRemaining--;
                        speechValue = speechPollsRemaining == 0 ? 99u : 0u;
                    }
                    // Omiai's 399c20 calls the base first, then consumes the
                    // genuine held-touch alternative produced by 399ca8.
                    if (Token == 0x1400560190000000UL && omiaiTouchResult)
                    { omiaiTouchResult = false; speechValue = 66; }
                    return ScenarioCommandResult.Completed(speechValue);
                case 455:
                    // The native stop leaves an already captured answer and the poll budget readable.
                    SpeechListening = false;
                    SpeechResultRequested = MicrophoneInputRequested = false;
                    (presentation as ILovePlusDreamSpeechPresentation)?.SetSpeechInputActive(false);
                    return synchronousResult;
                case 456:
                    ResetPointerState();
                    observedRegions.Clear();
                    TouchEnabled = true;
                    (presentation as ILovePlusDreamInputPresentation)?.SetTouchLayoutActive(true);
                    if (argumentCount >= 2)
                        Interaction.MoveTo(unchecked((int)arguments[argumentCount - 1]),
                            unchecked((int)arguments[argumentCount - 2]), 20);
                    presentation.SetTouchHint(true, -112, -84);
                    return synchronousResult;
                case 457:
                    TouchEnabled = false;
                    ResetPointerState();
                    if (!WipeEnabled) observedRegions.Clear();
                    (presentation as ILovePlusDreamInputPresentation)?.SetTouchLayoutActive(false);
                    presentation.SetTouchHint(false, 0, 0);
                    return synchronousResult;
                case 458:
                    observedRegions.Clear();
                    Interaction.ResetPosition();
                    return synchronousResult;
                case 459:
                    var rawSlot = argumentCount == 0 ? 0 : unchecked((int)arguments[argumentCount - 1]);
                    if (Token == RinkoLastLeafToken && rawSlot != 0)
                    {
                        leafFramesRemaining = 300;
                        leafMouthFrame = 0;
                        UpdateMouthPlaying();
                        return synchronousResult;
                    }
                    var mouthSlot = Math.Max(0, rawSlot);
                    if (mouthSlot >= profile.Mouths.Length || profile.Mouths[mouthSlot] == 0)
                        return synchronousResult;
                    activeMouthSlots.Add(mouthSlot);
                    MouthRequested = true;
                    UpdateMouthPlaying();
                    return synchronousResult;
                case 460:
                    leafFramesRemaining = leafMouthFrame = 0;
                    MouthRequested = false;
                    activeMouthSlots.Clear();
                    UpdateMouthPlaying();
                    return synchronousResult;
                case 461:
                    return WaitForPresentation(functionId, (uint)argumentCount);
                case 469:
                    inputFeedbackWait = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 469, "Dream input feedback");
                    return ScenarioCommandResult.Suspended(inputFeedbackWait, (uint)argumentCount, preserveNativeReturnValue: true);
                case 462:
                    ResetPointerState();
                    observedRegions.Clear();
                    (presentation as ILovePlusDreamInputPresentation)?.SetTouchLayoutActive(true);
                    if (argumentCount >= 2)
                        Interaction.MoveTo(unchecked((int)arguments[argumentCount - 1]),
                            unchecked((int)arguments[argumentCount - 2]), 20);
                    WipeEnabled = true;
                    wipeDistance = 0;
                    Interaction.SetWipeEnabled(true);
                    Interaction.SetWipeProgress(0);
                    presentation.SetTouchHint(true, -112, -84);
                    return synchronousResult;
                case 463:
                    WipeEnabled = false;
                    ResetPointerState();
                    Interaction.SetWipeEnabled(false);
                    if (!TouchEnabled)
                    {
                        observedRegions.Clear();
                        (presentation as ILovePlusDreamInputPresentation)?.SetTouchLayoutActive(false);
                        presentation.SetTouchHint(false, 0, 0);
                    }
                    return synchronousResult;
                case 464:
                    Arity(arguments, 5, functionId);
                    return ScenarioCommandResult.Completed(CheckWipe(arguments) ? 1u : 0u);
                case 465:
                    hasOrientation = false;
                    ShakeEnabled = true;
                    ResetShakeCounters();
                    return synchronousResult;
                case 466:
                    ShakeEnabled = false;
                    ResetShakeCounters();
                    return synchronousResult;
                case 467:
                case 468:
                    Arity(arguments, 2, functionId);
                    var shakeTime = GetShakeTime(unchecked((int)arguments[0]));
                    var limit = unchecked((int)arguments[1]);
                    return ScenarioCommandResult.Completed(shakeTime >= 0 &&
                        (functionId == 467 ? shakeTime >= limit : shakeTime <= limit) ? 1u : 0u);
                case 470:
                    int ReadFromEnd(int index) => argumentCount > index
                        ? unchecked((int)arguments[argumentCount - 1 - index]) : 0;
                    accelerationThreshold = ReadFromEnd(0) * .01f;
                    accelerationWindow = ReadFromEnd(1) / 16;
                    accelerationLower = ReadFromEnd(2);
                    accelerationUpper = ReadFromEnd(3);
                    accelerationFrames = accelerationHits = 0;
                    hasAcceleration = false;
                    AccelerationEnabled = true;
                    return synchronousResult;
                case 471:
                    AccelerationEnabled = false;
                    return synchronousResult;
                case 472:
                    InputType = argumentCount == 0 ? 0 : unchecked((int)arguments[argumentCount - 1]);
                    Interaction.SetInputType(InputType);
                    return synchronousResult;
                case 473:
                    HintsCleared?.Invoke();
                    return synchronousResult;
                default:
                    throw new NotSupportedException("Dream command " + functionId + " is outside the verified dream command domain.");
            }
        }

        private ScenarioCommandResult WaitForPresentation(uint command, uint value, int selector = 0)
        {
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, command, "Dream native wait");
            presentationWaits.Add(ticket.Id, (command, selector));
            pendingCommands.Add(command);
            return ScenarioCommandResult.Suspended(ticket, value, preserveNativeReturnValue: true);
        }

        public ScenarioAsyncTicket CreateAllWaitTicket()
        {
            ThrowIfDisposed();
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 0, "Dream cmdAllWait");
            barriers.Add(ticket.Id);
            return ticket;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket == null) return false;
            if (ReferenceEquals(registeredFadeWait, ticket))
            {
                if (!disposed && isScreenFading()) return false;
                registeredFadeWait = null;
            }
            if (ReferenceEquals(inputFeedbackWait, ticket))
            {
                if (!disposed && (presentation as ILovePlusDreamInputPresentation)?.IsInputFeedbackPlaying == true)
                    return false;
                inputFeedbackWait = null;
                return true;
            }
            if (deadlines.TryGetValue(ticket.Id, out var deadline))
            {
                if (!disposed && elapsed < deadline) return false;
                deadlines.Remove(ticket.Id);
                pendingCommands.Remove(447);
                return true;
            }
            if (presentationWaits.TryGetValue(ticket.Id, out var wait))
            {
                if (!disposed && !IsPresentationWaitComplete(wait.Command, wait.Selector)) return false;
                presentationWaits.Remove(ticket.Id);
                pendingCommands.Remove(wait.Command);
                return true;
            }
            if (!barriers.Contains(ticket.Id) || IsBusy) return false;
            barriers.Remove(ticket.Id);
            pendingCommands.Clear();
            return true;
        }

        private bool IsPresentationWaitComplete(uint command, int selector)
        {
            if (command is 442 or 443) return true; // no additional case in 37a44c
            if (presentation is not ILovePlusDreamCommandPresentation view) return !presentation.IsBusy;
            return command switch
            {
                439 => view.IsNextStageReady,
                444 => !view.IsWakingUp,
                446 => view.IsActionComplete(selector),
                449 => view.MovementState != 3,
                461 => view.MovementState == 0,
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            };
        }

        public void Dispose()
        {
            if (disposed) return;
            TouchEnabled = false;
            SpeechListening = false;
            hasTouch = false;
            speechResult = null;
            MouthRequested = false;
            voicePlaying = false;
            leafFramesRemaining = leafMouthFrame = 0;
            WipeEnabled = ShakeEnabled = AccelerationEnabled = false;
            SpeechResultRequested = MicrophoneInputRequested = false;
            ResetTransientInput();
            presentation.SetTouchHint(false, 0, 0);
            activeMouthSlots.Clear();
            UpdateMouthPlaying();
            presentation.ClearHint();
            pendingCommands.Clear();
            disposed = true;
        }

        public void SubmitPointerBegin(float x, float y)
        {
            ValidatePoint(x, y);
            pointerDown = true;
            previousX = LastTouchX = x;
            previousY = LastTouchY = y;
            hasSegment = false;
            hasTouch = TouchEnabled || AccelerationEnabled;
            (presentation as ILovePlusDreamInteractionPresentation)?.SetPointerPosition(x, y);
            (presentation as ILovePlusDreamProfilePresentation)?.SetPointerPressed(true);
        }

        public void SubmitPointerMove(float x, float y)
        {
            ValidatePoint(x, y);
            if (!pointerDown) return;
            previousX = LastTouchX;
            previousY = LastTouchY;
            LastTouchX = x;
            LastTouchY = y;
            hasSegment = true;
            (presentation as ILovePlusDreamInteractionPresentation)?.SetPointerPosition(x, y);
        }

        public void SubmitPointerEnd(float x, float y)
        {
            ValidatePoint(x, y);
            (presentation as ILovePlusDreamInteractionPresentation)?.SetPointerPosition(x, y);
            (presentation as ILovePlusDreamProfilePresentation)?.SetPointerPressed(false);
            pointerDown = false;
            hasSegment = false;
            // Keep the press latch for the next 448 poll, including short taps.
        }

        public void SubmitMicrophoneLevel(uint level)
        {
            ThrowIfDisposed();
            if (!SpeechListening) throw new InvalidOperationException("Microphone input is not active.");
            microphoneLevel = level;
            MicrophoneInputRequested = false;
        }

        public void SubmitOrientation(float xTurns, float zTurns)
        {
            ValidatePoint(xTurns, zTurns);
            orientationX = xTurns;
            if (!hasOrientation) { baselineX = xTurns; hasOrientation = true; }
        }

        public void SubmitAcceleration(float x, float y, float z)
        {
            ValidatePoint(x, y);
            ValidatePoint(z, 0);
            accelerationX = x; accelerationY = y; accelerationZ = z;
            if (!hasAcceleration)
            {
                previousAccelerationX = x; previousAccelerationY = y; previousAccelerationZ = z;
                hasAcceleration = true;
            }
        }

        public void ResetTransientInput()
        {
            ResetPointerState();
            heartPart = -1;
            omiaiTouchResult = omiaiTouchPhase = false; omiaiTouchCooldown = 0;
            hasAcceleration = hasOrientation = false;
            ResetShakeCounters();
        }

        public void ResetPointerState()
        {
            pointerDown = hasSegment = hasTouch = false;
            (presentation as ILovePlusDreamProfilePresentation)?.ResetPointerInput();
        }

        private void AdvanceOmiaiTouch()
        {
            if (Token != 0x1400560190000000UL || !SpeechListening || omiaiTouchResult) return;
            if (!pointerDown) { omiaiTouchPhase = false; omiaiTouchCooldown = 0; return; }
            if (omiaiTouchCooldown > 0) { omiaiTouchCooldown--; return; }
            if (!Inside(LastTouchX, LastTouchY, 218, 67, 221, 172) &&
                !Inside(LastTouchX, LastTouchY, -47, -41, 404, 237)) return;
            if (omiaiTouchPhase) { omiaiTouchPhase = false; omiaiTouchCooldown = 15; }
            else { omiaiTouchPhase = true; omiaiTouchResult = true; }
        }

        private void ResetShakeCounters()
        {
            shakeDirection = 5; shakeChanges = shakeFrames = 0;
        }

        private void RequestTextInput(bool microphone)
        {
            if (textQueryObserved) return;
            textQueryObserved = true;
            lastQueryWasMicrophone = microphone;
            TextInputAttempt++;
            if (microphone) MicrophoneInputRequested = true;
            else if (!speechResult.HasValue) SpeechResultRequested = true;
        }

        private bool CheckWipe(IReadOnlyList<uint> args)
        {
            if (!WipeEnabled) return false;
            var x = unchecked((int)args[4]); var y = unchecked((int)args[3]);
            var width = unchecked((int)args[2]); var height = unchecked((int)args[1]);
            ObserveInteractionRegion(x, y, width, height);
            if (!pointerDown || !hasSegment) return false;
            if (!InsideWithEdgePadding(LastTouchX, LastTouchY, x, y, width, height) ||
                !InsideWithEdgePadding(previousX, previousY, x, y, width, height)) return false;
            // Native 37c774 accumulates squared displacement, not path length,
            // and compares strictly against the fifth operand squared.
            var dx = LastTouchX - previousX; var dy = LastTouchY - previousY;
            wipeDistance += dx * dx + dy * dy;
            hasSegment = false;
            var threshold = unchecked((int)args[0]);
            var hit = wipeDistance > (double)threshold * threshold;
            if (hit) { wipeDistance = 0; Interaction.PlayInputAccepted(); }
            Interaction.SetWipeProgress(wipeDistance);
            return hit;
        }

        private uint CatJunction()
        {
            uint result = accelerationHits >= accelerationLower ? 1u : 0u;
            // Original 391878 returns immediately before inspecting touch if
            // the battle is still running and the hit lower bound is unmet.
            if (accelerationFrames < accelerationWindow && result == 0) return 0;
            if (accelerationFrames >= accelerationWindow)
                result = accelerationHits < accelerationUpper ? 3u : 2u;
            if (pointerDown && (Inside(LastTouchX, LastTouchY, 212, 76, 233, 168) ||
                Inside(LastTouchX, LastTouchY, 90, -64, 328, 192) ||
                Inside(LastTouchX, LastTouchY, -171, 0, 315, 320))) result = 4;
            return result;
        }

        private int GetShakeTime(int thresholdDegrees)
        {
            if (!ShakeEnabled || !hasOrientation) return -1;
            // All five layouts use native screen-orientation mode zero.
            var turns = orientationX - baselineX;
            // Unity gyro angles wrap at one revolution; use the shortest delta.
            turns -= (float)Math.Floor(turns + .5f);
            var delta = -turns * 360;
            var previous = shakeDirection;
            if (shakeDirection == 5)
            {
                if (delta <= -thresholdDegrees) shakeDirection = 1;
                else if (delta >= thresholdDegrees) shakeDirection = 0;
            }
            else if (shakeDirection == 0 ? delta <= -thresholdDegrees : delta >= thresholdDegrees)
                shakeDirection = 1 - shakeDirection;
            if (previous != shakeDirection)
            {
                if (previous == 5) shakeFrames = 0;
                else shakeChanges++;
            }
            return shakeChanges < 4 ? -1 : (int)(shakeFrames * (1f / 60) * 1000);
        }

        private bool SupportedAction(int action) => profile.HasAction(action);

        private void ValidateExpression(uint command, int slot, int expression)
        {
            var counts = command == 440 ? profile.Eyes : profile.Mouths;
            if (slot < 0 || slot >= counts.Length || counts[slot] == 0 || expression < 0)
                throw new NotSupportedException("Absent dream expression slot " + slot + ".");
            var act = command == 440 ? expression * (profile.GroupedEyes ? 3 : 1) : expression * 2 + 1;
            if (act >= counts[slot])
                throw new NotSupportedException("Dream " + Token.ToString("x16") + " expression " + expression +
                    " slot " + slot + " exceeds native loaded animation count " + counts[slot] + ".");
        }

        private void UpdateMouthPlaying()
        {
            if (presentation is ILovePlusDreamProfilePresentation multi)
            {
                var motion = presentation as ILovePlusDreamCommandPresentation;
                for (var slot = 0; slot < profile.Mouths.Length; slot++)
                {
                    if (profile.Mouths[slot] == 0) continue;
                    var leaf = slot == 0 && leafFramesRemaining > 0;
                    var talking = MouthRequested && voicePlaying && activeMouthSlots.Contains(slot);
                    multi.SetMouthPlaying(talking || leaf, slot);
                    // The Last Leaf uses the ten-entry 79f6c0 cue. A zero
                    // shape closes the selected group without clearing its gate.
                    var shape = leaf && leafMouthFrame < 10 ? (leafMouthFrame < 5 ? 2 : 0) :
                        (talking || leaf && voicePlaying) ? voiceShape : 0;
                    motion?.SetMouthShape(slot, talking || leaf ? shape : -1);
                }
            }
            else presentation.SetMouthPlaying(MouthRequested && voicePlaying);
        }

        private uint AccelerationJunction()
        {
            // 3922a8 (Rinko island) and 386158 (Nene Ooku) share the
            // counter thresholds, without cat's held-touch override.
            if (accelerationFrames >= accelerationWindow) return accelerationHits < accelerationUpper ? 3u : 2u;
            return accelerationHits >= accelerationLower ? 1u : 0u;
        }

        public void SubmitHeartPart(int part)
        {
            ThrowIfDisposed();
            // Native 394474 maps eight authored body panes. Index4 is the
            // central display value, not an interactive pane.
            if (part < 0 || part > 8 || part == 4) throw new ArgumentOutOfRangeException(nameof(part));
            if (HeartInputRequested) heartPart = part;
        }

        private uint HeartJunction()
        {
            // 3952a0, 39570c, 3957e4; counters advance per original query.
            if (heartState == 0) { heartState = 1; return 0; }
            if (heartState == 1)
            {
                heartState = 2; TouchEnabled = true; hasTouch = false;
                presentation.SetTouchHint(true, 0, 0);
                NotifyHeart(); return 0;
            }
            if (heartState == 2)
            {
                if (heartPart < 0) return 0;
                heartSelected = heartPart; heartPart = -1; heartRounds++;
                Array.Copy(heartValues, heartPrevious, 9);
                var sum = 0;
                for (var i = 0; i < 9; i++) if (i != 4) sum += heartValues[i];
                var delta = 15 + random.Next(5);
                heartValues[heartSelected] = unchecked((byte)(heartValues[heartSelected] +
                    (heartValues[heartSelected] > (sum >> 3) ? -delta : delta)));
                heartValues[4] = unchecked((byte)(heartValues[4] - 3 - random.Next(2)));
                heartState = 3; heartFeedback = 20; TouchEnabled = false;
                presentation.SetTouchHint(false, 0, 0); NotifyHeart(); return 0;
            }
            if (heartFeedback-- > 0) { NotifyHeart(); return 0; }
            var change = 0;
            for (var i = 0; i < 9; i++) change += heartValues[i] - heartPrevious[i];
            uint result = change > 0 ? 1u : 2u;
            if (change > 0) heartPositive++;
            if (heartRounds > 4) result = heartPositive >= 5 ? 3u : heartPositive >= 3 ? 4u : 5u;
            heartState = 0; NotifyHeart(); return result;
        }

        private void NotifyHeart() => (presentation as ILovePlusDreamProfilePresentation)?.SetHeartPanelState(
            HeartValues, heartSelected, Math.Max(0, heartFeedback));

        private static bool Inside(float px, float py, int x, int y, int width, int height) =>
            Math.Abs(px - x) <= Math.Abs((double)width) * .5 && Math.Abs(py - y) <= Math.Abs((double)height) * .5;

        private void ValidatePoint(float x, float y)
        {
            ThrowIfDisposed();
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y))
                throw new ArgumentOutOfRangeException(nameof(x));
        }

        public bool TryGetActiveInteractionBounds(out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = maxX = minY = maxY = 0f;
            if (!TouchEnabled && !WipeEnabled)
            {
                observedRegions.Clear();
                return false;
            }
            PruneObservedRegions();
            if (observedRegions.Count == 0) return false;
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            for (var index = 0; index < observedRegions.Count; index++)
            {
                var region = observedRegions[index];
                if (region.MinX < minX) minX = region.MinX;
                if (region.MaxX > maxX) maxX = region.MaxX;
                if (region.MinY < minY) minY = region.MinY;
                if (region.MaxY > maxY) maxY = region.MaxY;
            }
            return minX <= maxX && minY <= maxY;
        }

        private void ObserveInteractionRegion(int x, int y, int width, int height)
        {
            var absW = Math.Abs(width);
            var absH = Math.Abs(height);
            // Ignore full-canvas catch-all miss regions so localized edge targets drive framing.
            if (absW <= 0 || absH <= 0 || (absW >= 520 && absH >= 260)) return;
            var minX = Math.Max(-NativeHalfWidth, x - absW * 0.5f);
            var maxX = Math.Min(NativeHalfWidth, x + absW * 0.5f);
            var minY = Math.Max(-NativeHalfHeight, y - absH * 0.5f);
            var maxY = Math.Min(NativeHalfHeight, y + absH * 0.5f);
            PruneObservedRegions();
            for (var index = 0; index < observedRegions.Count; index++)
            {
                var existing = observedRegions[index];
                if (Math.Abs(existing.MinX - minX) < 0.5f && Math.Abs(existing.MaxX - maxX) < 0.5f &&
                    Math.Abs(existing.MinY - minY) < 0.5f && Math.Abs(existing.MaxY - maxY) < 0.5f)
                {
                    observedRegions[index] = new ObservedInteractionRegion(minX, maxX, minY, maxY, elapsed);
                    return;
                }
            }
            observedRegions.Add(new ObservedInteractionRegion(minX, maxX, minY, maxY, elapsed));
        }

        private void PruneObservedRegions()
        {
            for (var index = observedRegions.Count - 1; index >= 0; index--)
            {
                if (elapsed - observedRegions[index].ObservedAt > ObservedRegionLifetimeSeconds)
                    observedRegions.RemoveAt(index);
            }
        }

        private bool InsideWithEdgePadding(float px, float py, int x, int y, int width, int height)
        {
            if (Inside(px, py, x, y, width, height)) return true;
            var pad = EdgeTouchPadding;
            if (pad <= 0f) return false;
            var halfW = Math.Abs((double)width) * .5;
            var halfH = Math.Abs((double)height) * .5;
            var nearTop = y + halfH >= EdgeZoneThresholdY;
            var nearBottom = y - halfH <= -EdgeZoneThresholdY;
            var nearRight = x + halfW >= EdgeZoneThresholdX;
            var nearLeft = x - halfW <= -EdgeZoneThresholdX;
            if (!nearTop && !nearBottom && !nearRight && !nearLeft) return false;
            var minX = x - halfW - (nearLeft ? pad : (nearTop || nearBottom) ? pad * 0.5 : 0.0);
            var maxX = x + halfW + (nearRight ? pad : (nearTop || nearBottom) ? pad * 0.5 : 0.0);
            var minY = y - halfH - (nearBottom ? pad : nearTop ? pad * 0.5 : (nearLeft || nearRight) ? pad * 0.5 : 0.0);
            var maxY = y + halfH + (nearTop ? pad : nearBottom ? pad * 0.5 : (nearLeft || nearRight) ? pad * 0.5 : 0.0);
            return px >= minX && px <= maxX && py >= minY && py <= maxY;
        }

        private bool CheckTouch(int x, int y, int width, int height)
        {
            if (!TouchEnabled) return false;
            ObserveInteractionRegion(x, y, width, height);
            if (!hasTouch) return false;
            // Inclusive edges match 37a008 after native 37c8c4 transforms the
            // rectangle. Checking before the host transform is equivalent.
            var hit = InsideWithEdgePadding(LastTouchX, LastTouchY, x, y, width, height);
            if (hit)
            {
                hasTouch = false;
                (presentation as ILovePlusDreamInteractionPresentation)?.PlayInputAccepted();
            }
            return hit;
        }

        private ScenarioAsyncTicket CreateTimer(uint milliseconds)
        {
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, milliseconds, "Dream drWait");
            deadlines.Add(ticket.Id, elapsed + milliseconds / 1000.0);
            pendingCommands.Add(447);
            return ticket;
        }

        private bool HasPendingTimer()
        {
            foreach (var deadline in deadlines.Values)
                if (elapsed < deadline) return true;
            return false;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusDreamSession));
        }

        private static void RequireZeroSlot(uint slot, uint functionId)
        {
            if (slot != 0) throw new NotSupportedException("Wedding command " + functionId + " only has heroine slot zero.");
        }

        private static void Arity(IReadOnlyList<uint> arguments, int count, uint functionId)
        {
            if (arguments.Count != count)
                throw new FormatException("Dream command " + functionId + " requires " + count + " argument(s).");
        }
    }
}
