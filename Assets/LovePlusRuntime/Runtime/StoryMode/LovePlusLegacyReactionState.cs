using System;

namespace LovePlus.Scenario
{
    /// <summary>The child+58 transient bytes consumed by557ef0; the callback writes
    /// the actual bound relationship record and flags owner, never a save-key cache.</summary>
    public sealed class LovePlusLegacyReactionState
    {
        public byte Level14 { get; set; }
        public byte Stage108 { get; set; }
        public ushort Count10A { get; set; }
        public ushort Count10C { get; set; }
        public ushort Count10E { get; set; }
        public byte Flag110 { get; set; }
        public uint ValueEC { get; set; }
        public bool ReserveBoost50 { get; set; }
        public bool[] TransitionFlags { get; } = new bool[6];
        public byte Mode { get; set; }
        public short CachedReaction { get; internal set; } //+be shared by D2, D5 and D6.
        internal uint VoiceToken { get; set; } = uint.MaxValue;
        internal byte KissPhase { get; set; } // +124
        internal short KissRequestedMode { get; set; } // +128
        internal byte KissDrawMode { get; private set; } // +112
        internal byte KissSpecial; // +114 also changes during D6 input.
        internal byte SetKissDrawMode(byte mode)
        {
            var previous = KissDrawMode;
            if (mode == 4) KissSpecial = 4;
            else if (mode <= 5) KissSpecial = 0;
            KissDrawMode = mode;
            return previous;
        }

        internal uint ReadOrWriteKissStatus(NativeCommandContext context)
        {
            switch (context.Operation.function_id)
            {
                case 244:
                    Success = (byte)(context.Arguments.Count > 0 && context.RequireLastArgument() != 0 ? 1 : 0);
                    return 1;
                case 245: return unchecked((uint)(sbyte)Success);
                case 248: return SkinshipPhase;
                case 249: return unchecked((uint)CachedReaction);
                case 250: return KissPhase;
                case 252: return SkinshipEndType;
                default: throw new ArgumentOutOfRangeException(nameof(context));
            }
        }

        internal ushort KissCount { get; set; } // +11c
        public byte VoiceSelectionMode { get; set; } //+19, separate from the input's +1 mode.
        public byte StartMode { get; internal set; }
        public byte InputPreviousMode { get; internal set; }
        public byte InputEntryCountdown { get; internal set; }
        public byte InputEntryResult { get; internal set; }
        public bool NativeInputBlocked { get; internal set; }

        // The sibling legacy colour controller's +98 cache, shared by D2/D5/D6.
        public float FaceStrengthGauge { get; private set; }
        internal bool FaceStrengthSampling { get; private set; }
        private long? lastFaceStrengthSample;

        internal bool StartFaceStrength()
        {
            if (FaceStrengthSampling) return false;
            FaceStrengthSampling = true;
            FaceStrengthGauge = 0;
            lastFaceStrengthSample = null;
            return true;
        }

        // 5737e0/573878 stop sampling but leave the original +98 value readable.
        internal void StopFaceStrength() => FaceStrengthSampling = false;

        internal void SampleFaceStrength(long milliseconds, int? presetColourMode, byte? relationship40,
            LovePlusLegacySkinshipPoints points, Func<bool> dateSkill24)
        {
            if (lastFaceStrengthSample.HasValue && milliseconds - lastFaceStrengthSample.Value < 600) return;
            lastFaceStrengthSample = milliseconds;
            // 571068 advances its sample clock before checking for an applied face.
            if (!presetColourMode.HasValue || !relationship40.HasValue) return;
            var baseGauge = presetColourMode.Value == 0 ? .1f : .5f;
            var skill = dateSkill24();
            var total = points.Reserve + points.Read(1, skill) + points.Read(2, skill);
            var gauge = baseGauge + (1f - baseGauge) * (total * .002f);
            FaceStrengthGauge = relationship40.Value != 0 ? 1f : Math.Max(0f, Math.Min(1f, gauge));
        }

        internal void CaptureOrdinaryController(LovePlusLegacyOrdinaryInput input, bool entered)
        {
            Mode = input.Mode; InputPreviousMode = input.PreviousMode;
            InputEntryCountdown = input.EntryCountdown; InputEntryResult = input.EntryResult;
            //566378 after the actual55fe50 result: a selected ordinary
            //controller1..4 publishes7..10 only when55fe50 accepts entry.
            if (entered && !NativeInputBlocked && Mode >= 1 && Mode <= 4) StartMode = (byte)(Mode + 6);
        }
        private object nativeModelOwner;
        private Func<bool> nativeModelPresent;
        internal void BindNativeModelPresence(object owner, Func<bool> present)
        { nativeModelOwner = owner; nativeModelPresent = present; }
        internal void UnbindNativeModelPresence(object owner)
        {
            if (!ReferenceEquals(nativeModelOwner, owner)) return;
            nativeModelOwner = null; nativeModelPresent = null;
        }
        internal void InitializeNativeIdleStartMode()
        {
            //567a3c and the ordinary 56776c exit write +f0 and reset input
            //through 55fa48 after the actual first model check.
            if (nativeModelPresent?.Invoke() == true)
            {
                StartMode = 1;
                InputPreviousMode = Mode;
                Mode = InputEntryCountdown = Level14 = 0;
            }
        }
        public void ApplyNativeReactionMotion(byte reactionKind)
        {
            //57d4ac checks the actual first model, then its special reaction
            //before attempting to read an FF0 motion row.
            if (Mode == 1 || nativeModelPresent?.Invoke() != true) return;
            if (reactionKind == 10 || reactionKind == 11) StartMode = 3;
            else if (reactionKind == 22) StartMode = 11;
        }
        public sbyte SkinshipSituation { get; set; }
        public sbyte LastTouchPosition { get; set; }
        public sbyte KissEnding { get; internal set; } = -1;
        public LovePlusNaughtySkinshipTaskSlots NaughtyTasks { get; } = new LovePlusNaughtySkinshipTaskSlots();
        public byte FirstControllerState { get; set; } = 1;
        public byte SecondControllerState { get; set; } = 29;
        //5793a8 selects the unsigned byte of the shared child at +104 or +105.
        public uint ReadNaughtyStatus() => Mode switch
        {
            1 => FirstControllerState,
            2 => SecondControllerState,
            _ => 0u
        };
        //57a3c0 checks Mode 1 -> +104 == 0x19 (25), Mode 2 -> +105 == 0x24 (36).
        public bool CheckNaughtyTouchFinished() => Mode == 1
            ? FirstControllerState == 0x19
            : Mode == 2 && SecondControllerState == 0x24;
        public byte Success { get; set; }
        public byte SkinshipPhase { get; set; }
        public byte ApproachType { get; set; } = 1;
        internal byte KissRefrain { get; set; } // +118
        internal byte KissFinishType { get; set; } // +119
        internal ushort RefrainCount { get; set; } // +120
        internal ushort ForeverCount { get; set; } // +122
        public byte SkinshipEndType { get; set; }
        public byte ConditionMode { get; set; }
        public byte TemporaryRelationshipChange { get; set; }
        public byte PreviousRelationshipChange { get; set; }
        internal void ExitSkinshipScript()
        {
            if (TemporaryRelationshipChange != 0) PreviousRelationshipChange = 1;
            TemporaryRelationshipChange = 0;
        }

        //402d28/266 -> child+113: last argument is the girl, preceding
        //argument is truncated to a byte. The child is shared across nested scripts.
        internal uint SetApproach(NativeCommandContext context, uint girl)
        {
            var count = context.Arguments.Count;
            if (count < 2) return (uint)count;
            if (context.RequireLastArgument() != girl) return 0;
            ApproachType = unchecked((byte)context.Arguments[count - 2]);
            return 1;
        }

        internal void RecordKissChain(ScenarioGameState player, bool forever)
        {
            if (player != null)
            {
                LovePlusRenewalKissStatistics.RecordChainResult(player, forever ? 0 : 1, forever ? 2 : 0);
                if (!forever) LovePlusLegacyKissPlayerState.RecordRefrain(player);
            }
            if (forever)
                ForeverCount = (ushort)Math.Min(ushort.MaxValue, ForeverCount + 1);
            else
                RefrainCount = (ushort)Math.Min(ushort.MaxValue, RefrainCount + 1);
        }

        public void ApplyCommands(byte[] commands, Func<byte> readRelationship40,
            Action<byte> writeRelationship40, Action<uint> setFlag = null)
        {
            if (commands == null || commands.Length != 6) throw new ArgumentException("The original reaction contains exactly six commands.", nameof(commands));
            if (readRelationship40 == null || writeRelationship40 == null) throw new ArgumentNullException();
            foreach (var command in commands)
            {
                switch (command)
                {
                    case 0x20:
                        if (Mode == 1) FirstControllerState = 0x19;
                        else if (Mode == 2) SecondControllerState = 0x24;
                        SkinshipPhase = 9;
                        break;
                    case 0x23:
                        if (readRelationship40() == 0) TemporaryRelationshipChange = 1;
                        writeRelationship40(1);
                        break;
                    case 0x2c:
                        if (SkinshipEndType == 0) SkinshipEndType = 2;
                        break;
                    case 0x2d:
                        if (SkinshipEndType == 2) SkinshipEndType = 3;
                        break;
                    case 0x2e: ConditionMode = 0; break;
                    case 0x2f: ConditionMode = 1; break;
                    case 0x30: ConditionMode = 2; break;
                    case 0x31:
                    case 0x32:
                        ApproachType = (byte)(command == 0x31 ? 1 : 0);
                        if (Mode == 1) FirstControllerState = 0x1a;
                        else if (Mode == 2) SecondControllerState = 0x25;
                        break;
                    case 0x33:
                    case 0x34:
                        ApproachType = (byte)(command == 0x34 ? 1 : 0);
                        if (Mode == 1) FirstControllerState = 0x1b;
                        else if (Mode == 2) SecondControllerState = 0x26;
                        SkinshipPhase = (byte)(command == 0x33 ? 8 : 7);
                        break;
                    case 0x35:
                        FirstControllerState = 0x1b;
                        SkinshipPhase = 6;
                        break;
                    case 0x36: setFlag?.Invoke(0x040005fe); break;
                    case 0x37:
                    case 0x38:
                    case 0x39: setFlag?.Invoke(0x040005ff); break;
                }
            }
        }
    }
}
