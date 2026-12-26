using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Task D5 (5620e0), sharing the old interaction child across script calls.
    /// Script243 waits for a real input/table reaction; it never synthesizes a result.
    /// Presentation owns the original model, collision regions and motion queue.</summary>
    public sealed partial class LovePlusLegacySkinshipSession : IDisposable
    {
        public interface IHost
        {
            bool Ready { get; }
            long Milliseconds { get; }
            bool PollMotionCompletion();
            bool IsFirstMotionPlaying { get; }
            bool IsSecondMotionPlaying { get; }
            bool IsVoicePlaying { get; }
            int EnvironmentClass { get; }
            bool HasFirstItem { get; }
            bool HasSecondItem { get; }
            void BeginInput(Func<int, bool> enabledRegion, Action<bool, bool, int, float, float> sample);
            void EndInput();
            void PlayMotion(int selector, int delayMilliseconds, bool queued);
        }
        public interface IModelPresence { bool HasNativeFirstModel { get; } }
        public interface IManagerReadiness { bool LegacyManagerReady { get; } }
        public interface IFacePresetSource
        {
            long FaceSampleMilliseconds { get; }
            int? AppliedFacePresetColourMode { get; }
        }
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLegacySkinshipResources resources;
        private readonly IHost host;
        private readonly Func<ushort, uint> randomBelow;
        private readonly Func<bool> dateSkill24;
        private readonly Func<int?> dateEvaluation;
        private readonly Action<uint, bool> writeFlag;
        private readonly Func<LovePlusRenewalSsbResource> ssb;
        public ushort KissCount { get => State.KissCount; private set => State.KissCount = value; }
        public byte KissFinishType => State.KissFinishType;
        private readonly LovePlusLegacyJudgeContext context = new LovePlusLegacyJudgeContext();
        private byte[] pendingCommands = new byte[6];
        private short[] pendingValues = new short[6];
        private uint previousReaction;
        private long deadline, started;
        private int taskPhase;
        private int targetGood, targetBad;
        private byte selectedReactionKind;
        private byte goodRegion, badRegion;
        private bool disposed, previousHeld;
        private long pressStarted;
        private float pressX, pressY;
        private int pressRegion;
        public LovePlusLegacySkinshipPoints Points { get; }
        public LovePlusLegacyReactionState State { get; }
        public short Reaction { get => State.CachedReaction; private set => State.CachedReaction = value; }
        public uint VoiceToken { get => State.VoiceToken; private set => State.VoiceToken = value; }
        public int MotionRow { get; private set; } = -1;
        public int AcceptedPresses { get; private set; }
        public bool Active => taskPhase != 0 || kissTask != 0 || naughtyTask != 0 || naughtyStartupQueued || lingeringWaitActive;
        public bool AcceptsPointer => pointerBound && (kissOwnsPointer ? IsKissContinuationPending : (State.SkinshipPhase == 2 || naughtyTask != 0 || lingeringWaitActive));
        private ScenarioAsyncTicket touchTicket, kissTicket;
        public ScenarioAsyncTicket PendingTicket => boundRuntime?.PendingTicket == touchTicket && touchTicket != null
            ? touchTicket : kissTicket ?? naughtyTicket ?? touchTicket;
        public event Action<ScenarioAsyncTicket, uint> ResultReady;
        public event Action<ScenarioAsyncTicket> WaitStarted;

        public LovePlusLegacySkinshipSession(LovePlusLoverModeState lover, LovePlusLegacySkinshipResources resources,
            LovePlusLegacySkinshipPoints points, IHost host, Func<ushort, uint> randomBelow,
            Func<bool> dateSkill24, Func<int?> dateEvaluation, Action<uint, bool> writeFlag, Func<LovePlusRenewalSsbResource> ssb = null, LovePlusLegacyReactionState reaction = null)
        {
            this.ssb = ssb;
            State = reaction ?? new LovePlusLegacyReactionState();
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.resources = resources ?? throw new ArgumentNullException(nameof(resources));
            Points = points ?? throw new ArgumentNullException(nameof(points));
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            State.BindNativeModelPresence(this, () => NativeModelPresent);
            this.randomBelow = randomBelow ?? throw new ArgumentNullException(nameof(randomBelow));
            this.dateSkill24 = dateSkill24 ?? throw new ArgumentNullException(nameof(dateSkill24));
            this.dateEvaluation = dateEvaluation ?? throw new ArgumentNullException(nameof(dateEvaluation));
            this.writeFlag = writeFlag ?? throw new ArgumentNullException(nameof(writeFlag));
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            PrepareCommandBinding(commands, runtime);
            ConfigureNaughtyAndLingeringCommands(commands);
            RegisterCommand(commands, 223, c => ScenarioCommandResult.Completed(State.StartMode));
            RegisterCommand(commands, 234, c => ScenarioCommandResult.Completed(unchecked((uint)State.LastTouchPosition)));
            RegisterCommand(commands, 237, c => ScenarioCommandResult.Completed(unchecked((uint)State.SkinshipSituation)));
            RegisterCommand(commands, 262, c => ScenarioCommandResult.Completed(unchecked((uint)State.KissEnding)));
            RegisterCommand(commands, 864, LovePlusReviewedInteractionCommands.ExecuteNaughtyEnd);
            RegisterCommand(commands, 865, LovePlusReviewedInteractionCommands.ExecuteNaughtyStatus);
            RegisterCommand(commands, 242, c => StartLegacyCommand(c));
            RegisterCommand(commands, 243, _ => ContinueTouch(registeredWaits));
            RegisterCommand(commands, 247, _ => ScenarioCommandResult.Completed(EndTouch(true) ? 1u : 0u));
            foreach (var id in new uint[] { 244, 245, 248, 249, 250, 252 })
                RegisterCommand(commands, id, c => ScenarioCommandResult.Completed(State.ReadOrWriteKissStatus(c)));
            RegisterCommand(commands, 275, c => ScenarioCommandResult.Completed(State.ApproachType));
            RegisterCommand(commands, 225, c => ScenarioCommandResult.Completed(unchecked((uint)ReadReaction(
                c.Arguments.Count == 1 ? unchecked((byte)c.RequireLastArgument()) : (byte)0))));
        }

        private NativeCommandRegistry boundCommands;
        private bool NativeModelPresent => host is IModelPresence model ? model.HasNativeFirstModel : host.Ready;
        private ScenarioRuntime boundRuntime;
        private int commandGeneration, inputGeneration;
        private bool registeredWaits;
        private bool touchStartupQueued, kissStartupQueued;
        private bool kissOwnsPointer, pointerBound;
        private bool ManagerReady => !(host is IManagerReadiness manager) || manager.LegacyManagerReady;

        public void BindRegisteredWaits() => registeredWaits = true;

        public static bool UsesRegisteredWait(uint native) => native is 218 or 239 or 242 or 243 or 260 or 862 or 863;

        public bool PollRegisteredWait(ScenarioRuntime runtime, uint native)
        {
            if (!registeredWaits || disposed || runtime == null || !ReferenceEquals(runtime, boundRuntime)) return false;
            if (native is 218 or 862 or 863)
                return PollNaughtyOrLingeringRegisteredWait(native);
            if (native == 239 && kissStartupQueued)
            {
                kissStartupQueued = false;
                if (ManagerReady) BeginKissStartup(State.KissRequestedMode);
            }
            if (native == 242 && touchStartupQueued)
            {
                touchStartupQueued = false;
                if (ManagerReady) BeginTouchStartup();
            }
            if (!ManagerReady) return false;
            return native switch
            {
                239 => kissTicket?.Payload == native,
                242 => touchTicket?.Payload == native,
                243 => State.SkinshipPhase == 2,
                260 => IsKissContinuationPending,
                _ => false
            };
        }

        private ScenarioCommandResult StartLegacyCommand(NativeCommandContext context)
        {
            LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.ClearLegacyInterrupt();
            if (context.Operation.function_id == 242)
            {
                EndTouch(false);
                if (!registeredWaits) return BeginTouchStartup();
                touchStartupQueued = true;
            }
            else
            {
                if (kissHost == null) throw new InvalidOperationException("D6 requires its active presentation.");
                State.KissRequestedMode = context.Arguments.Count == 0 ? (short)0 : unchecked((short)context.RequireLastArgument());
                CancelKiss();
                if (!registeredWaits) return BeginKissStartup(State.KissRequestedMode);
                kissStartupQueued = true;
            }
            return ScenarioCommandResult.Completed(1);
        }

        private void PrepareCommandBinding(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            ThrowIfDisposed();
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (runtime != null && kissGame != null && !ReferenceEquals(runtime.GameState, kissGame))
                throw new InvalidOperationException("Legacy interaction must share its actual game state.");
            var changed = !ReferenceEquals(boundCommands, commands) || runtime != null && !ReferenceEquals(boundRuntime, runtime);
            if (!changed) return;
            if (PendingTicket != null)
                throw new InvalidOperationException("Finish or cancel the old interaction wait before rebinding.");
            commandGeneration++;
            touchStartupQueued = kissStartupQueued = false;
            boundCommands = commands;
            boundRuntime = runtime;
        }

        private void RegisterCommand(NativeCommandRegistry commands, uint id, NativeCommandHandler handler)
        {
            var generation = commandGeneration;
            commands.Register(id, context =>
            {
                ThrowIfDisposed();
                if (generation != commandGeneration || !ReferenceEquals(commands, boundCommands) ||
                    boundRuntime != null && !ReferenceEquals(context.Runtime, boundRuntime) ||
                    kissGame != null && !ReferenceEquals(context.GameState, kissGame))
                    throw new InvalidOperationException("Legacy interaction command belongs to an inactive scene.");
                return handler(context);
            }, replace: true);
        }

        private void BindTaskPointer(bool kiss)
        {
            if (pointerBound && kissOwnsPointer == kiss) return;
            if (pointerBound)
            {
                CancelPointerGesture();
                host.EndInput();
            }
            kissOwnsPointer = kiss;
            pointerBound = true;
            var generation = ++inputGeneration;
            host.BeginInput(region => !disposed && generation == inputGeneration &&
                    (kiss ? IsKissRegion(region) : IsEnabledRegion(region)),
                (pressed, held, region, x, y) =>
                {
                    if (disposed || generation != inputGeneration) return;
                    if (kiss) SampleKiss(pressed, held, region, x, y);
                    else Sample(pressed, held, region, x, y);
                });
        }

        private void ReleaseTaskPointer(bool kiss, bool restoreOther)
        {
            if (!pointerBound || kissOwnsPointer != kiss) return;
            inputGeneration++;
            pointerBound = false;
            host.EndInput();
            if (restoreOther && (kiss ? taskPhase >= 4 : kissTask >= 5))
                BindTaskPointer(!kiss);
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLegacySkinshipSession));
        }

        private ScenarioCommandResult Suspend(uint native, string label)
        {
            ref var slot = ref (native is 239 or 260 ? ref kissTicket : ref touchTicket);
            if (slot != null) throw new InvalidOperationException("The same legacy task already owns a script wait.");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, native, label);
            slot = ticket;
            WaitStarted?.Invoke(ticket);
            return ScenarioCommandResult.Suspended(ticket);
        }
        public ScenarioCommandResult Start()
        {
            ThrowIfDisposed();
            EndTouch(false);
            return BeginTouchStartup();
        }

        private ScenarioCommandResult BeginTouchStartup()
        {
            State.Success = State.SkinshipPhase = State.Stage108 = State.Flag110 = 0;
            State.Count10A = State.Count10C = State.Count10E = 0;
            State.ValueEC = 0; State.SkinshipEndType = 2;
            Array.Clear(State.TransitionFlags, 0, 6);
            started = host.Milliseconds;
            taskPhase = 1;
            return Suspend(242, "Original D5 model and input startup");
        }
        public ScenarioCommandResult Continue() => ContinueTouch(false);

        private ScenarioCommandResult ContinueTouch(bool registered)
        {
            ThrowIfDisposed();
            if (taskPhase == 0) return ScenarioCommandResult.Completed(0);
            if (taskPhase == 4 || taskPhase == 7)
                EnterInput();
            else if (taskPhase == 5 || taskPhase == 6)
            {
                State.ApplyCommands(pendingCommands, ReadRelationship, lover.SetLegacyRelationship40, id => writeFlag(id, true));
                pendingCommands = new byte[6]; pendingValues = new short[6];
                if (State.SkinshipPhase < 6 || State.SkinshipPhase > 9)
                {
                    EnterInput();
                    if (Points.Reserve == 255) State.SkinshipPhase = 6;
                    PlayIdle(0);
                    if (State.Flag110 != 0) { SelectTargets(); State.Flag110 = 0; }
                }
            }
            else if (taskPhase == 8) State.SkinshipPhase = 9;
            return !registered && State.SkinshipPhase == 2 ? Suspend(243, "Original D5 touch reaction") : ScenarioCommandResult.Completed(1);
        }
        private byte ReadRelationship() => lover.SharedByte40 ?? throw new NotSupportedException("Original relationship byte40 has not been observed.");
        private void EnterInput()
        {
            State.SkinshipPhase = 2; taskPhase = 5;
            started = host.Milliseconds; deadline = started + 1000;
        }
        public void Tick(float deltaSeconds = 1f / 30f)
        {
            if (!Active || disposed) return;
            SampleFaceStrength();
            if (kissTask != 0) TickKiss(deltaSeconds);
            if (taskPhase != 0 && !disposed) TickTouch();
            if ((naughtyTask != 0 || lingeringWaitActive) && !disposed) TickNaughtyAndLingering();
        }
        private void TickTouch()
        {
            if (taskPhase == 1)
            {
                if (!resources.Ready || !host.Ready) return;
                writeFlag(0x040005fe, false); writeFlag(0x040005ff, false);
                taskPhase = 2; return;
            }
            if (taskPhase == 2) { taskPhase = 3; return; }
            if (taskPhase == 3)
            {
                taskPhase = 4; State.SkinshipPhase = 1;
                targetGood = 0; SelectTargets(); PlayIdle(0);
                BeginFaceStrength();
                if (kissTask < 5) BindTaskPointer(false);
                CompleteWait(false); return;
            }
            if (State.SkinshipPhase == 2 && taskPhase == 5)
            {
                if (host.Milliseconds > deadline)
                {
                    React(2, 0, 0);
                    deadline = host.Milliseconds + 1000;
                }
                if (State.SkinshipPhase == 2)
                {
                    var total = Points.Read(1, dateSkill24()) + Points.Read(2, dateSkill24()) + Points.Reserve;
                    if (total >= 500 || State.TransitionFlags[2]) { State.ApproachType = 0; State.SkinshipPhase = 8; }
                    else if (State.TransitionFlags[3] || State.TransitionFlags[4]) { State.ApproachType = 1; State.SkinshipPhase = 7; }
                    else if (State.TransitionFlags[5]) State.SkinshipPhase = 9;
                    if (State.SkinshipPhase != 2) taskPhase = 8;
                }
            }
            if (State.SkinshipPhase != 2 && touchTicket?.Payload == 243) CompleteWait(false);
        }

        private void BeginFaceStrength()
        {
            //5739bc immediately calls 5734fc when the controller changes from idle.
            if (State.StartFaceStrength()) SampleFaceStrength();
        }

        public void SetOrdinaryFaceStrengthSampling(bool enabled)
        {
            if (disposed) return;
            if (enabled) BeginFaceStrength();
            else State.StopFaceStrength();
        }

        public void SampleFaceStrength()
        {
            if (!disposed && State.FaceStrengthSampling && host is IFacePresetSource face)
                State.SampleFaceStrength(face.FaceSampleMilliseconds, face.AppliedFacePresetColourMode,
                    lover.SharedByte40, Points, dateSkill24);
        }
        //553104 dispatches the tap callback on release, below200ms and
        //squared native-screen displacement36. A held pointer is not a tap.
        public void Sample(bool pressed, bool held, int nativeRegion, float nativeX, float nativeY)
        {
            if (!Active) { previousHeld = held; return; }
            if (taskPhase == 0 && (naughtyTask != 0 || lingeringWaitActive))
            {
                TrySampleNaughtyOrLingering(pressed, held, nativeRegion, nativeX, nativeY);
                return;
            }
            var released = previousHeld && !held; previousHeld = held;
            if (taskPhase != 5 || State.SkinshipPhase != 2) return;
            if (pressed) { pressStarted = host.Milliseconds; pressX = nativeX; pressY = nativeY; pressRegion = nativeRegion; }
            if (held) deadline = host.Milliseconds + 10000;
            var dx = nativeX - pressX; var dy = nativeY - pressY;
            if (!released || host.Milliseconds - pressStarted >= 200 || dx * dx + dy * dy >= 36 || !IsEnabledRegion(pressRegion)) return;
            AcceptedPresses++;
            var mapped = RegionMap[pressRegion];
            var axis = mapped == goodRegion ? (byte)1 : mapped == badRegion ? (byte)3 : (byte)2;
            React(3, axis, pressRegion);
        }
        private static bool IsEnabledRegion(int region) => region == 1 || region == 2 || region == 3 || region == 4 || region == 5 ||
            region == 6 || region == 10 || region == 11 || region == 12 || region == 13 || region == 14 || region == 15 || region == 22 || region == 23;
        private void SelectTargets()
        {
            var previous = targetGood;
            do { targetGood = (int)randomBelow(4); } while (targetGood == previous);
            var points = unchecked((byte)Points.Read(State.Mode, dateSkill24()));
            var tier = points >= 103 ? 0 : points >= 71 ? 1 : points >= 39 ? 2 : 3;
            goodRegion = LovePlusLegacyKissTouchRules.Target(lover.GirlId, State.Mode, tier, targetGood);
            do
            {
                targetBad = (int)randomBelow(3);
                badRegion = LovePlusLegacyKissTouchRules.Target(lover.GirlId, State.Mode, tier, targetBad + 4);
            } while (badRegion == goodRegion);
        }
        private void PlayIdle(int action)
        {
            var stage = State.Stage108;
            var selector = stage == 0 ? 482 + (int)randomBelow(3) : stage == 1 ? 478 + (int)randomBelow(4) :
                stage == 2 ? 474 + (int)randomBelow(4) : stage == 3 || stage == 4 ? 471 + (int)randomBelow(3) : 522;
            if (action == 3 || action == 4 || action == 5 || action == 10 || action == 11) selector = 1061;
            host.PlayMotion(selector, 0, false);
        }
        private void React(byte action, byte axis, int rawRegion)
        {
            var region = JudgeRegionMap[rawRegion];
            if (region == 11 && State.ConditionMode == 0) region = 10;
            var variant = rawRegion == 7 ? 1 : rawRegion >= 10 && rawRegion <= 23 ? (rawRegion % 2 == 0 ? 2 : 3) : 0;
            context.HasPlayerOwner = true; context.Points = Points; context.DateSkill24 = dateSkill24();
            context.CharacterType = (uint)lover.CharacterType.Value; context.Feeling = (short)lover.Feeling.Value;
            context.Level14 = State.Level14; context.Stage108 = State.Stage108; context.Count10A = State.Count10A;
            context.Count10C = State.Count10C; context.Count10E = State.Count10E; context.ValueEC = State.ValueEC;
            context.Relationship40 = ReadRelationship(); context.StartedMilliseconds = started; context.CurrentMilliseconds = () => host.Milliseconds;
            context.DateEvaluation = dateEvaluation(); context.RandomBelow = randomBelow;
            context.IsFirstMotionPlaying = () => host.IsFirstMotionPlaying; context.IsSecondMotionPlaying = () => host.IsSecondMotionPlaying;
            context.IsModelMotionPlaying = () => host.PollMotionCompletion(); context.IsVoicePlaying = () => host.IsVoicePlaying;
            var selected = LovePlusLegacyReactionSelection.Select(resources, 5, action, axis, region, (byte)variant,
                State.ConditionMode, context, new LovePlusLegacySkinshipVoiceSelection.Input((uint)lover.CharacterType.Value, 3,
                    (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value), (ushort)lover.Feeling.Value, (sbyte)region),
                0, previousReaction, host.EnvironmentClass, host.HasFirstItem, host.HasSecondItem, randomBelow);
            //561cc0 publishes local_3d after56470c and the real judge query.
            //Idle/timeout actions with no selected row retain the previous
            //region; raw press/drag coordinates alone must not publish it.
            if (selected.JudgeRow >= 0 || action >= 3) State.LastTouchPosition = unchecked((sbyte)region);
            if (selected.JudgeRow < 0) { Reaction = 0; VoiceToken = uint.MaxValue; return; }
            var kind = selectedReactionKind = selected.Kind;
            MotionRow = selected.MotionRow;
            pendingCommands = selected.Commands; pendingValues = selected.Values;
            Reaction = unchecked((short)selected.Reaction); VoiceToken = selected.VoiceToken;
            if (selected.HasResponse) previousReaction = selected.Reaction;
            LovePlusLegacyReactionEffects.Apply(pendingCommands, pendingValues, State, Points, dateSkill24(), host.Milliseconds - started,
                lover.ApplyDateFeelingDelta, lover.AddLegacyPersonalityFirst, lover.AddLegacyPersonalitySecond);
            if (!selected.HasResponse && action < 3) return;
            deadline = host.Milliseconds + 1000;
            if (State.SkinshipPhase == 2 && (kind == 20 ? Reaction > 0 : VoiceToken != uint.MaxValue))
            {
                State.SkinshipPhase = (byte)(kind == 20 ? 3 : 4); taskPhase = 6;
                PlayReactionMotion();
            }
        }
        private void PlayReactionMotion()
        {
            //57d4ac: these response kinds select a dedicated controller and
            //publish+f0 even without an FF0 motion-list row. Mode1 retains it.
            State.ApplyNativeReactionMotion(selectedReactionKind);
            if (MotionRow < 0) return;
            var start = Read16(resources.Motions, MotionRow * 16 + 12);
            var count = Read16(resources.Motions, MotionRow * 16 + 14);
            var queued = false; var delay = 500;
            for (var index = 0; index < count; index++)
            {
                var offset = (start + index) * 4; var command = resources.Commands[offset];
                var value = Read16(resources.Commands, offset + 2);
                if (command == 2 && value != -1) { host.PlayMotion(value, queued ? delay : 0, queued); queued = true; delay = 500; }
                else if (command == 3) delay = value * 1000;
            }
        }
        private int ReadReaction(byte selector)
        {
            if (selector < 1 || selector > 5 || !resources.Ready) return Reaction;
            //This session binds the current Lover. Its relationship vtable
            //returns 3, independently of the root's NativeMode. 57ad0c uses
            //72693c (mode 2) to set +bc, and 558a4c then reads +54's day counter.
            var specialRelationship = lover.NativeMode == 2 && lover.DaysSinceCounterReset >= 30;
            return LovePlusLegacySkinshipVoiceSelection.SelectScript(resources.Reactions, resources.ReactionCategories,
                (uint)lover.CharacterType.Value, 3, (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value),
                selector < 4 ? selector + 18 : 22, 0, ReadRelationship(), specialRelationship, State.VoiceSelectionMode, randomBelow);
        }
        private void CompleteWait(bool kiss)
        {
            ref var slot = ref (kiss ? ref kissTicket : ref touchTicket);
            var ticket = slot;
            slot = null;
            if (ticket != null) ResultReady?.Invoke(ticket, 1);
        }
        public void CancelPointerGesture()
        {
            previousHeld = kissHeld = false;
            pressRegion = kissPressRegion = 0;
            CancelHeldKiss();
        }

        private bool EndTouch(bool finish, bool restoreOther = true)
        {
            if (taskPhase == 0) return false;
            taskPhase = 0;
            touchTicket = null;
            previousHeld = false;
            pressRegion = 0;
            ReleaseTaskPointer(false, restoreOther);
            if (finish)
            {
                State.SkinshipPhase = 1;
                Reaction = 0;
            }
            return true;
        }

        public void End()
        {
            if (disposed) return;
            touchStartupQueued = kissStartupQueued = false;
            CancelLingeringWait();
            State.NaughtyTasks.Retire();
            EndTouch(true, false);
            CancelKiss(false);
            State.StopFaceStrength();
        }
        public void Dispose()
        {
            if (disposed) return;
            End();
            disposed = true;
            State.UnbindNativeModelPresence(this);
            commandGeneration++;
            boundCommands = null; boundRuntime = null;
            ResultReady = null; WaitStarted = null; LingeringDialogueReenableRequested = null;
        }
        private static short Read16(byte[] bytes, int offset) => unchecked((short)(bytes[offset] | bytes[offset + 1] << 8));
        private static uint Read32(byte[] bytes, int offset) => (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
        private static readonly byte[] RegionMap = { 0, 1, 2, 6, 8, 4, 10, 0, 0, 4, 5, 5, 3, 3, 11, 11, 0, 0, 0, 0, 0, 0, 12, 12 };
        private static readonly byte[] JudgeRegionMap = { 0, 1, 2, 15, 15, 15, 8, 11, 12, 4, 4, 4, 3, 3, 9, 9, 5, 5, 10, 10, 6, 6, 7, 7 };
    }
}
