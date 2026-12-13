using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LovePlus.Scenario
{
    public sealed class LovePlusBcseqExecution
    {
        public int EntryOffset;
        public int TicksPerQuarterNote;
        public int RandomValueCount;
        public LovePlusBcseqEvent[] Events = Array.Empty<LovePlusBcseqEvent>();
        public LovePlusBcseqTrackResult[] Tracks = Array.Empty<LovePlusBcseqTrackResult>();
        public LovePlusBcseqContinuation Continuation;
    }

    public sealed class LovePlusBcseqEvent
    {
        public int Tick;
        public int Track;
        public string Kind;
        public int[] Values = Array.Empty<int>();
        public int SourceOffset;
    }

    public sealed class LovePlusBcseqTrackResult
    {
        public int Track;
        public int EntryOffset;
        public int EndTick;
        public int? LoopStartTick;
        public int? LoopEndTick;
        public string TerminatedBy;
        public int ExecutedCommandCount;
    }

    public sealed class LovePlusBcseqNaturalNoteWait
    {
        public double DurationSeconds;
        public bool Loops;
    }

    public sealed class LovePlusBcseqLoopContinuation
    {
        public int StartOffset;
        public int StartTick;
        public int Remaining;
    }

    public sealed class LovePlusBcseqTrackContinuation
    {
        public int Track;
        public int EntryOffset;
        public int ResumeOffset;
        public int Tick;
        public bool NoteWait;
        public int CurrentProgram;
        public bool Condition;
        public int[] CallStack = Array.Empty<int>();
        public LovePlusBcseqLoopContinuation[] LoopStack =
            Array.Empty<LovePlusBcseqLoopContinuation>();
    }

    public sealed class LovePlusBcseqTrackVariableContinuation
    {
        public int Track;
        public short[] Values = Array.Empty<short>();
    }

    public sealed class LovePlusBcseqContinuation
    {
        public int EntryOffset;
        public int TicksPerQuarterNote;
        public int TempoBpm;
        public int EnabledTracks;
        public Dictionary<int, int> TrackOffsets = new Dictionary<int, int>();
        public int[] StartedTracks = Array.Empty<int>();
        public short[] LocalVariables = Array.Empty<short>();
        public short[] GlobalVariables = Array.Empty<short>();
        public LovePlusBcseqTrackVariableContinuation[] TrackVariables =
            Array.Empty<LovePlusBcseqTrackVariableContinuation>();
        public LovePlusBcseqTrackContinuation[] Tracks =
            Array.Empty<LovePlusBcseqTrackContinuation>();
        public ulong PortableRngState;
    }

    /// <summary>
    /// Nintendo's 16 signed global sequence variables. The sound system owns
    /// this bank across sequence-player lifetimes; local and track variables
    /// are reset by the interpreter for every playback.
    /// </summary>
    public sealed class LovePlusBcseqGlobalState
    {
        private readonly short[] values = new short[16];

        public LovePlusBcseqGlobalState()
        {
            Reset();
        }

        public void Reset()
        {
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = -1;
            }
        }

        public int GetOriginalVariable(int variable)
        {
            return values[ToIndex(variable)];
        }

        public void SetOriginalVariable(int variable, int value)
        {
            values[ToIndex(variable)] = unchecked((short)value);
        }

        private static int ToIndex(int variable)
        {
            if (variable < 16 || variable >= 32)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(variable), variable, "BCSEQ global variable must be 16..31.");
            }
            return variable - 16;
        }
    }

    /// <summary>
    /// Executes the recovered BCSEQ command IR through one control-flow loop.
    /// The command semantics mirror the research executor. PortablePcg32 is an
    /// explicit port RNG boundary and is not presented as Nintendo's RNG.
    /// </summary>
    public static class LovePlusBcseqInterpreter
    {
        private sealed class LoopFrame
        {
            public int Start;
            public int StartTick;
            public int Remaining;
        }

        private sealed class PortablePcg32
        {
            private ulong state;

            public PortablePcg32(ulong value, bool restoredState = false)
            {
                if (restoredState)
                {
                    state = value;
                }
                else
                {
                    state = unchecked(value + 0x853C49E6748FEA9BUL);
                    NextUInt();
                }
            }

            public ulong State => state;

            private uint NextUInt()
            {
                var old = state;
                state = unchecked(old * 6364136223846793005UL + 1442695040888963407UL);
                var xorShifted = (uint)(((old >> 18) ^ old) >> 27);
                var rotation = (int)(old >> 59);
                return (xorShifted >> rotation) | (xorShifted << ((-rotation) & 31));
            }

            public int NextInclusive(int first, int second)
            {
                var low = Math.Min(first, second);
                var high = Math.Max(first, second);
                var span = (ulong)((long)high - low + 1L);
                if (span == 0 || span > uint.MaxValue)
                {
                    throw new FormatException("BCSEQ random range is outside portable RNG bounds.");
                }
                var bound = (uint)span;
                var threshold = unchecked((uint)(0u - bound)) % bound;
                uint value;
                do
                {
                    value = NextUInt();
                }
                while (value < threshold);
                return (int)(low + (long)(value % bound));
            }
        }

        public static LovePlusBcseqExecution Execute(
            LovePlusRandomSequenceData sequence,
            int entryOffset,
            ulong portableSeed,
            LovePlusBcseqGlobalState globalState = null,
            Func<int, int, int, LovePlusBcseqNaturalNoteWait> naturalNoteWait = null,
            int initialProgram = 0,
            int controlLoopIterations = 1,
            LovePlusBcseqContinuation continuation = null,
            IReadOnlyCollection<int> continuationTracks = null,
            int maximumCommandsPerTrack = 2_000_000)
        {
            if (sequence?.commands == null)
            {
                throw new ArgumentNullException(nameof(sequence));
            }
            var commands = sequence.commands.ToDictionary(command => command.offset);
            if (!commands.ContainsKey(entryOffset))
            {
                throw new FormatException($"BCSEQ entry 0x{entryOffset:X} is not a command.");
            }
            if (controlLoopIterations < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(controlLoopIterations),
                    "BCSEQ control-loop iteration count must be positive.");
            }
            if (continuation != null && continuation.EntryOffset != entryOffset)
            {
                throw new FormatException("BCSEQ continuation entry offset differs.");
            }
            if (continuation == null && continuationTracks != null)
            {
                throw new FormatException(
                    "BCSEQ continuation track selection has no continuation.");
            }
            var rng = new PortablePcg32(
                continuation?.PortableRngState ?? portableSeed,
                continuation != null);
            if (globalState == null)
            {
                globalState = new LovePlusBcseqGlobalState();
                if (continuation != null)
                {
                    if (continuation.GlobalVariables?.Length != 16)
                    {
                        throw new FormatException(
                            "BCSEQ continuation global-variable bank differs.");
                    }
                    for (var variable = 16; variable < 32; variable++)
                    {
                        globalState.SetOriginalVariable(
                            variable, continuation.GlobalVariables[variable - 16]);
                    }
                }
            }
            var localVariables = continuation == null
                ? NewVariableBank()
                : CloneVariableBank(continuation.LocalVariables, "local");
            var trackVariables = continuation == null
                ? new Dictionary<int, short[]>()
                : continuation.TrackVariables.ToDictionary(
                    row => row.Track,
                    row => CloneVariableBank(row.Values, $"track {row.Track}"));
            var ticksPerQuarter = continuation?.TicksPerQuarterNote ?? 48;
            var tempoBpm = continuation?.TempoBpm ?? 120;
            var enabledTracks = continuation?.EnabledTracks ?? 0xFFFF;
            var randomValueCount = 0;
            var trackOffsets = continuation == null
                ? new Dictionary<int, int>()
                : new Dictionary<int, int>(continuation.TrackOffsets);
            var startedTracks = continuation == null
                ? new HashSet<int>()
                : new HashSet<int>(continuation.StartedTracks);
            var events = new List<LovePlusBcseqEvent>();
            var results = new List<LovePlusBcseqTrackResult>();
            var nextTrackStates = new List<LovePlusBcseqTrackContinuation>();

            short[] NewVariableBank()
            {
                var bank = new short[16];
                for (var index = 0; index < bank.Length; index++)
                {
                    bank[index] = -1;
                }
                return bank;
            }

            short[] CloneVariableBank(short[] source, string name)
            {
                if (source == null || source.Length != 16)
                {
                    throw new FormatException(
                        $"BCSEQ continuation {name} variable bank differs.");
                }
                return source.ToArray();
            }

            (short[] Bank, int Index) VariableBank(int track, int variable)
            {
                variable &= 0xFF;
                if (variable < 16)
                {
                    return (localVariables, variable);
                }
                if (variable < 32)
                {
                    return (null, variable);
                }
                if (variable < 48)
                {
                    if (!trackVariables.TryGetValue(track, out var bank))
                    {
                        bank = NewVariableBank();
                        trackVariables.Add(track, bank);
                    }
                    return (bank, variable - 32);
                }
                throw new FormatException($"BCSEQ variable index {variable} is outside 0..47.");
            }

            int GetVariable(int track, int variable)
            {
                var location = VariableBank(track, variable);
                return location.Bank == null
                    ? globalState.GetOriginalVariable(location.Index)
                    : location.Bank[location.Index];
            }

            void SetVariable(int track, int variable, int value)
            {
                var location = VariableBank(track, variable);
                if (location.Bank == null)
                {
                    globalState.SetOriginalVariable(location.Index, value);
                }
                else
                {
                    location.Bank[location.Index] = unchecked((short)value);
                }
            }

            int Resolve(int track, int[] values, int start, string mode)
            {
                if (mode == "literal")
                {
                    if (values.Length - start != 1)
                    {
                        throw new FormatException("BCSEQ literal argument is malformed.");
                    }
                    return values[start];
                }
                if (mode == "variable")
                {
                    if (values.Length - start != 1)
                    {
                        throw new FormatException("BCSEQ variable argument is malformed.");
                    }
                    return GetVariable(track, values[start]);
                }
                if (mode == "random")
                {
                    if (values.Length - start != 2)
                    {
                        throw new FormatException("BCSEQ random argument is malformed.");
                    }
                    randomValueCount++;
                    return rng.NextInclusive(values[start], values[start + 1]);
                }
                throw new FormatException($"Unknown BCSEQ argument mode {mode}.");
            }

            void AddEvent(int tick, int track, string kind, int source, params int[] values)
            {
                events.Add(new LovePlusBcseqEvent
                {
                    Tick = tick,
                    Track = track,
                    Kind = kind,
                    Values = values,
                    SourceOffset = source,
                });
            }

            string StateKey(
                int pc,
                List<int> calls,
                List<LoopFrame> loops,
                bool noteWait,
                int currentProgram,
                bool currentCondition,
                short[] currentTrackVariables)
            {
                var value = new StringBuilder(1200);
                value.Append(pc).Append('|')
                    .Append(noteWait ? '1' : '0').Append('|')
                    .Append(currentProgram).Append('|')
                    .Append(currentCondition ? '1' : '0').Append('|');
                foreach (var call in calls)
                {
                    value.Append(call).Append(',');
                }
                value.Append('|');
                foreach (var loop in loops)
                {
                    value.Append(loop.Start).Append(':').Append(loop.Remaining).Append(',');
                }
                value.Append('|');
                foreach (var variable in localVariables)
                {
                    value.Append(variable).Append(',');
                }
                value.Append('|');
                for (var variable = 16; variable < 32; variable++)
                {
                    value.Append(globalState.GetOriginalVariable(variable)).Append(',');
                }
                value.Append('|');
                foreach (var variable in currentTrackVariables)
                {
                    value.Append(variable).Append(',');
                }
                return value.ToString();
            }

            void ExecuteTrack(
                int track,
                int startOffset,
                LovePlusBcseqTrackContinuation resume = null)
            {
                var tick = resume?.Tick ?? 0;
                var pc = resume?.ResumeOffset ?? startOffset;
                // CTR/Cafe CSEQ tracks start with C7 NoteWait enabled.
                var noteWait = resume?.NoteWait ?? true;
                var currentProgram = resume?.CurrentProgram ?? initialProgram;
                // The comparison flag is initialized per track.
                var condition = resume?.Condition ?? true;
                if (!trackVariables.TryGetValue(track, out var currentTrackVariables))
                {
                    currentTrackVariables = NewVariableBank();
                    trackVariables[track] = currentTrackVariables;
                }
                var callStack = resume == null
                    ? new List<int>()
                    : new List<int>(resume.CallStack);
                var loopStack = resume == null
                    ? new List<LoopFrame>()
                    : resume.LoopStack.Select(row => new LoopFrame
                    {
                        Start = row.StartOffset,
                        StartTick = row.StartTick,
                        Remaining = row.Remaining,
                    }).ToList();
                var firstTickByPc = new Dictionary<int, int>();
                var seenStates = new Dictionary<string, int>(StringComparer.Ordinal);
                var executed = 0;
                int? loopStartTick = resume == null ? null : tick;
                int? loopEndTick = null;
                var terminatedBy = "end_track";
                var completedControlLoops = 0;
                int? resumeOffset = null;

                while (true)
                {
                    if (executed >= maximumCommandsPerTrack)
                    {
                        throw new FormatException(
                            $"BCSEQ track {track} exceeded command limit at 0x{pc:X}.");
                    }
                    if (!commands.TryGetValue(pc, out var command))
                    {
                        throw new FormatException(
                            $"BCSEQ execution reached non-command 0x{pc:X}.");
                    }
                    if (!firstTickByPc.ContainsKey(pc))
                    {
                        firstTickByPc.Add(pc, tick);
                    }
                    var stateKey = StateKey(
                        pc, callStack, loopStack, noteWait, currentProgram, condition,
                        currentTrackVariables);
                    if (seenStates.TryGetValue(stateKey, out var repeatedTick))
                    {
                        if (!loopStartTick.HasValue)
                        {
                            loopStartTick = repeatedTick;
                        }
                        completedControlLoops++;
                        if (completedControlLoops < controlLoopIterations)
                        {
                            seenStates.Clear();
                            firstTickByPc.Clear();
                            continue;
                        }
                        loopEndTick = tick;
                        terminatedBy = "repeated_machine_state";
                        resumeOffset = pc;
                        break;
                    }
                    seenStates.Add(stateKey, tick);
                    executed++;
                    var nextPc = pc + command.size;

                    if (command.conditional && !condition)
                    {
                        pc = nextPc;
                        continue;
                    }

                    if (command.extended)
                    {
                        var opcode = command.opcode;
                        if (opcode >= 0x80 && opcode <= 0x8B)
                        {
                            var variable = command.arguments[0] & 0xFF;
                            var operand = Resolve(
                                track, command.arguments, 1, command.argument_mode);
                            var old = GetVariable(track, variable);
                            int value;
                            switch (opcode)
                            {
                                case 0x80: value = operand; break;
                                case 0x81: value = unchecked(old + operand); break;
                                case 0x82: value = unchecked(old - operand); break;
                                case 0x83: value = unchecked(old * operand); break;
                                case 0x84: value = operand == 0 ? old : old / operand; break;
                                case 0x85:
                                    value = operand >= 0
                                        ? unchecked(old << operand)
                                        : old >> -operand;
                                    break;
                                case 0x86:
                                    randomValueCount++;
                                    value = rng.NextInclusive(0, Math.Max(0, operand));
                                    break;
                                case 0x87: value = old & operand; break;
                                case 0x88: value = old | operand; break;
                                case 0x89: value = old ^ operand; break;
                                case 0x8A: value = ~old; break;
                                default: value = operand == 0 ? old : old % operand; break;
                            }
                            SetVariable(track, variable, value);
                        }
                        else if (opcode >= 0x90 && opcode <= 0x95)
                        {
                            var variable = command.arguments[0] & 0xFF;
                            var operand = Resolve(
                                track, command.arguments, 1, command.argument_mode);
                            var left = GetVariable(track, variable);
                            switch (opcode)
                            {
                                case 0x90: condition = left == operand; break;
                                case 0x91: condition = left >= operand; break;
                                case 0x92: condition = left > operand; break;
                                case 0x93: condition = left <= operand; break;
                                case 0x94: condition = left < operand; break;
                                default: condition = left != operand; break;
                            }
                        }
                        pc = nextPc;
                        continue;
                    }

                    var normalOpcode = command.opcode;
                    if (normalOpcode < 0x80)
                    {
                        var duration = Math.Max(0, Resolve(
                            track, command.arguments, 1, command.argument_mode));
                        AddEvent(
                            tick, track, "note", command.offset,
                            normalOpcode, ClampMidi(command.arguments[0]), duration);
                        if (noteWait)
                        {
                            if (duration > 0)
                            {
                                tick += duration;
                            }
                            else if (naturalNoteWait != null)
                            {
                                var lifetime = naturalNoteWait(
                                    currentProgram,
                                    normalOpcode,
                                    ClampMidi(command.arguments[0]));
                                if (lifetime == null)
                                {
                                    throw new FormatException(
                                        "Duration-zero natural note wait did not resolve.");
                                }
                                if (lifetime.Loops)
                                {
                                    terminatedBy = "looping_note_finish_wait";
                                    goto TrackComplete;
                                }
                                if (lifetime.DurationSeconds <= 0 ||
                                    double.IsNaN(lifetime.DurationSeconds) ||
                                    double.IsInfinity(lifetime.DurationSeconds))
                                {
                                    throw new FormatException(
                                        "Duration-zero natural note wait extent is invalid.");
                                }
                                tick += Math.Max(1, (int)Math.Round(
                                    lifetime.DurationSeconds * tempoBpm *
                                    ticksPerQuarter / 60.0));
                            }
                        }
                    }
                    else
                    {
                        switch (normalOpcode)
                        {
                            case 0x80:
                                tick += Math.Max(0, Resolve(
                                    track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0x81:
                                currentProgram = Resolve(
                                    track, command.arguments, 0, command.argument_mode);
                                AddEvent(tick, track, "program", pc, currentProgram);
                                break;
                            case 0x88:
                                var childTrack = command.arguments[0];
                                if (childTrack >= 0 && childTrack < 16)
                                {
                                    trackOffsets[childTrack] = command.arguments[1];
                                }
                                break;
                            case 0x89:
                                var target = command.arguments[0];
                                if (!command.conditional &&
                                    firstTickByPc.TryGetValue(target, out var firstTick))
                                {
                                    if (!loopStartTick.HasValue)
                                    {
                                        loopStartTick = firstTick;
                                    }
                                    completedControlLoops++;
                                    if (completedControlLoops < controlLoopIterations)
                                    {
                                        pc = target;
                                        seenStates.Clear();
                                        firstTickByPc.Clear();
                                        continue;
                                    }
                                    loopEndTick = tick;
                                    terminatedBy = "backward_jump_loop";
                                    resumeOffset = target;
                                    goto TrackComplete;
                                }
                                pc = target;
                                continue;
                            case 0x8A:
                                callStack.Add(nextPc);
                                pc = command.arguments[0];
                                continue;
                            case 0xB0:
                                var timebase = Resolve(
                                    track, command.arguments, 0, command.argument_mode);
                                if (timebase > 0)
                                {
                                    ticksPerQuarter = timebase;
                                }
                                break;
                            case 0xC0:
                                AddEvent(tick, track, "pan", pc,
                                    ClampMidi(Resolve(
                                        track, command.arguments, 0, command.argument_mode)));
                                break;
                            case 0xC1:
                                AddEvent(tick, track, "volume", pc,
                                    ClampMidi(Resolve(
                                        track, command.arguments, 0, command.argument_mode)));
                                break;
                            case 0xC2:
                                AddEvent(tick, track, "master_volume", pc,
                                    ClampMidi(Resolve(
                                        track, command.arguments, 0, command.argument_mode)));
                                break;
                            case 0xC3:
                                AddEvent(tick, track, "transpose", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xC4:
                                AddEvent(tick, track, "pitch_bend", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xC5:
                                AddEvent(tick, track, "pitch_bend_range", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xC7:
                                noteWait = command.arguments[0] != 0;
                                break;
                            case 0xC9:
                                AddEvent(tick, track, "portamento_control", pc,
                                    command.arguments[0]);
                                break;
                            case 0xCA:
                                AddEvent(tick, track, "modulation", pc,
                                    ClampMidi(Resolve(
                                        track, command.arguments, 0, command.argument_mode)));
                                break;
                            case 0xCB:
                                AddEvent(tick, track, "vibrato_rate", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xCD:
                                AddEvent(tick, track, "vibrato_depth", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xCE:
                                AddEvent(tick, track, "portamento", pc,
                                    command.arguments[0]);
                                break;
                            case 0xCF:
                                AddEvent(tick, track, "portamento_time", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xD0:
                            case 0xD1:
                            case 0xD2:
                            case 0xD3:
                                var envelopeKind = new[] { "attack", "decay", "sustain", "release" }[
                                    normalOpcode - 0xD0];
                                AddEvent(tick, track, envelopeKind, pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xD4:
                                loopStack.Add(new LoopFrame
                                {
                                    Start = nextPc,
                                    StartTick = tick,
                                    Remaining = Math.Max(0, Resolve(
                                        track, command.arguments, 0, command.argument_mode)),
                                });
                                break;
                            case 0xD5:
                                AddEvent(tick, track, "expression", pc,
                                    ClampMidi(Resolve(
                                        track, command.arguments, 0, command.argument_mode)));
                                break;
                            case 0xDF:
                                AddEvent(tick, track, "sustain_pedal", pc,
                                    command.arguments[0]);
                                break;
                            case 0xE0:
                                AddEvent(tick, track, "vibrato_delay", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xE1:
                                var tempo = Resolve(
                                    track, command.arguments, 0, command.argument_mode);
                                if (tempo > 0)
                                {
                                    tempoBpm = tempo;
                                    AddEvent(tick, track, "tempo_bpm", pc, tempo);
                                }
                                break;
                            case 0xE3:
                                AddEvent(tick, track, "sweep_pitch", pc,
                                    Resolve(track, command.arguments, 0, command.argument_mode));
                                break;
                            case 0xFC:
                                if (loopStack.Count == 0)
                                {
                                    throw new FormatException("BCSEQ loop end has no loop start.");
                                }
                                var loop = loopStack[loopStack.Count - 1];
                                if (loop.Remaining == 0)
                                {
                                    if (!loopStartTick.HasValue)
                                    {
                                        loopStartTick = loop.StartTick;
                                    }
                                    completedControlLoops++;
                                    if (completedControlLoops < controlLoopIterations)
                                    {
                                        pc = loop.Start;
                                        seenStates.Clear();
                                        firstTickByPc.Clear();
                                        continue;
                                    }
                                    loopEndTick = tick;
                                    terminatedBy = "infinite_loop_command";
                                    resumeOffset = loop.Start;
                                    goto TrackComplete;
                                }
                                loop.Remaining--;
                                if (loop.Remaining > 0)
                                {
                                    pc = loop.Start;
                                    continue;
                                }
                                loopStack.RemoveAt(loopStack.Count - 1);
                                break;
                            case 0xFD:
                                if (callStack.Count == 0)
                                {
                                    terminatedBy = "return_without_caller";
                                    goto TrackComplete;
                                }
                                pc = callStack[callStack.Count - 1];
                                callStack.RemoveAt(callStack.Count - 1);
                                continue;
                            case 0xFE:
                                enabledTracks = command.arguments[0];
                                break;
                            case 0xFF:
                                terminatedBy = "end_track";
                                goto TrackComplete;
                        }
                    }
                    pc = nextPc;
                }

            TrackComplete:
                results.Add(new LovePlusBcseqTrackResult
                {
                    Track = track,
                    EntryOffset = startOffset,
                    EndTick = tick,
                    LoopStartTick = loopStartTick,
                    LoopEndTick = loopEndTick,
                    TerminatedBy = terminatedBy,
                    ExecutedCommandCount = executed,
                });
                if (resumeOffset.HasValue)
                {
                    nextTrackStates.Add(new LovePlusBcseqTrackContinuation
                    {
                        Track = track,
                        EntryOffset = startOffset,
                        ResumeOffset = resumeOffset.Value,
                        Tick = tick,
                        NoteWait = noteWait,
                        CurrentProgram = currentProgram,
                        Condition = condition,
                        CallStack = callStack.ToArray(),
                        LoopStack = loopStack.Select(row =>
                            new LovePlusBcseqLoopContinuation
                            {
                                StartOffset = row.Start,
                                StartTick = row.StartTick,
                                Remaining = row.Remaining,
                            }).ToArray(),
                    });
                }
            }

            if (continuation == null)
            {
                ExecuteTrack(0, entryOffset);
                startedTracks.Add(0);
            }
            else
            {
                foreach (var state in continuation.Tracks.OrderBy(value => value.Track))
                {
                    if (continuationTracks == null || continuationTracks.Contains(state.Track))
                    {
                        ExecuteTrack(state.Track, state.EntryOffset, state);
                    }
                    else
                    {
                        nextTrackStates.Add(state);
                    }
                }
            }
            while (true)
            {
                var pendingTracks = trackOffsets.Keys
                    .Where(track => !startedTracks.Contains(track) &&
                        (enabledTracks & (1 << track)) != 0)
                    .OrderBy(track => track)
                    .ToArray();
                if (pendingTracks.Length == 0)
                {
                    break;
                }
                foreach (var track in pendingTracks)
                {
                    startedTracks.Add(track);
                    ExecuteTrack(track, trackOffsets[track]);
                }
            }
            LovePlusBcseqContinuation nextContinuation = null;
            if (nextTrackStates.Count > 0)
            {
                nextContinuation = new LovePlusBcseqContinuation
                {
                    EntryOffset = entryOffset,
                    TicksPerQuarterNote = ticksPerQuarter,
                    TempoBpm = tempoBpm,
                    EnabledTracks = enabledTracks,
                    TrackOffsets = new Dictionary<int, int>(trackOffsets),
                    StartedTracks = startedTracks.OrderBy(value => value).ToArray(),
                    LocalVariables = localVariables.ToArray(),
                    GlobalVariables = Enumerable.Range(16, 16)
                        .Select(variable => unchecked((short)
                            globalState.GetOriginalVariable(variable)))
                        .ToArray(),
                    TrackVariables = trackVariables.OrderBy(value => value.Key)
                        .Select(value => new LovePlusBcseqTrackVariableContinuation
                        {
                            Track = value.Key,
                            Values = value.Value.ToArray(),
                        }).ToArray(),
                    Tracks = nextTrackStates.OrderBy(value => value.Track).ToArray(),
                    PortableRngState = rng.State,
                };
            }
            return new LovePlusBcseqExecution
            {
                EntryOffset = entryOffset,
                TicksPerQuarterNote = ticksPerQuarter,
                RandomValueCount = randomValueCount,
                Events = events.ToArray(),
                Tracks = results.OrderBy(value => value.Track).ToArray(),
                Continuation = nextContinuation,
            };
        }

        private static int ClampMidi(int value) => Math.Max(0, Math.Min(127, value));
    }
}
