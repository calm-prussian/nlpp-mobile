using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original relationship/Player parameter bodies. Inputs belong to
    /// the actual script or its transaction, never the rendered heroine or KVS.</summary>
    public static class LovePlusRelationshipParameterCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            //Context+98 -> Process+e4, independent of Replay+298.
            public int ContextMode;
            public bool RelationshipPresent = true;
            public LovePlusLoverModeState Lover;
            public Func<uint, LovePlusRelationshipState> Friends;
            public bool PlayerPresent = true;
            public ScenarioGameState PlayerState;
            public LovePlusFriendMailCallbackState PlayerAxes;
            //The independent global Date singleton. A non-Date host explicitly
            //supplies false, even if it has an ordinary event archive.
            public bool DatePresent;
            public LovePlusLoverDateScriptState DateScript;
            public Action<uint, uint> DateFeelingDelta;
            public Action Validate;
            //Only347/932 opt into this narrow activity publication. Other
            //commands retain their existing fields and commit contract.
            public LovePlusHairLengthRequestWrites HairLengthRequests;
            public LovePlusFriendStateWrites FriendStateWrites;
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }

        private static readonly uint[] ids =
            { 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 94, 95, 96, 97, 100, 101, 857 };
        public static IReadOnlyList<uint> Ids => ids;
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs inputs)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { inputs = null; return false; }
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Parameter commands belong to a retired ScriptProcess.");
            inputs = binding.Inputs;
            return true;
        }

        //Only the launch builder may inspect an unfinished configuration (for
        //example Quiz inputs before Outing installs the actual Process). This
        //does not authorize dispatch: Execute still checks the sealed binding.
        public static bool TryGetConfigurationInputs(ScenarioRuntime runtime, out Inputs inputs)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { inputs = null; return false; }
            inputs = binding.Inputs;
            return true;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        //An explicit component owner can configure only the bodies it owns.
        //Enclosing sessions retain their VM/transaction/retirement guards.
        public static void Configure(NativeCommandRegistry commands, Inputs inputs, params uint[] selectedIds)
        {
            if (commands == null || inputs == null) throw new ArgumentNullException();
            foreach (var id in SelectIds(selectedIds))
                commands.Register(id, c => Execute(c, inputs), replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs,
            params uint[] selectedIds)
        {
            Bind(runtime, inputs);
            foreach (var id in SelectIds(selectedIds)) commands.Register(id, c =>
            {
                if (!ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Parameter commands belong to another VM.");
                return Execute(c);
            }, replace: true);
        }

        private static uint[] SelectIds(uint[] selectedIds)
        {
            if (selectedIds == null || selectedIds.Length == 0) return ids;
            foreach (var id in selectedIds)
                if (Array.IndexOf(ids, id) < 0) throw new ArgumentOutOfRangeException(nameof(selectedIds));
            return selectedIds;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (!NeedsProcess(command)) return MissingProcess(command);
            if (TryGetBoundInputs(command.Runtime, out var input)) return Execute(command, input);
            if (command.Runtime.LoverScriptProcess != null || command.Runtime.LoverDateStageContext != null)
                throw new NotSupportedException("The actual relationship/Player parameter owners have not been bound.");
            return MissingProcess(command);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command, Inputs input)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!NeedsProcess(command)) return MissingProcess(command);
            input?.Validate?.Invoke();
            if (input?.ProcessPresent != true) return MissingProcess(command);
            var argc = (uint)command.Arguments.Count;
            var native = command.Operation.function_id;
            //90 ignores all supplied arguments and only asks the actual e4
            //and72693c (mode2), unlike audio's mode2/3 retained-partner getter.
            if (native == 90) return Done(input.ContextMode == 0 && input.RelationshipPresent &&
                input.Lover?.NativeMode == 2 ? unchecked((uint)input.Lover.GirlId) : uint.MaxValue);
            var last = command.RequireLastArgument();
            switch (native)
            {
                case 83:
                    return Done(IsRetainedLover(input, last) ? (uint)LovePlusLoverFeelingTick.FriendshipLevel(
                        unchecked((uint)(input.Lover.Friendship ?? throw Unknown("Lover friendship")))) : 0u);
                case 85: return Done(FeelingLevel(input, last));
                case 86:
                    if (input.Replay == 1 || !HasRecord(input, last)) return Done(1);
                    var type = CharacterType(input, last);
                    return Done(type >= 4 ? 1u : (uint)LovePlusLoverTelephoneRules.FeelingTier(
                        (int)type, unchecked((short)RawFeeling(input, last))));
                case 88: return Done(RawFeeling(input, last));
                case 91: return Done(CharacterType(input, last));
                case 92:
                    if (last >= 3) return Done(0);
                    var character = CharacterType(input, last);
                    return Done(character < 4 ? (uint)LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(
                        last, (int)character) : 0u);
                case 96:
                    if (!input.PlayerPresent) return Done(0);
                    return Done(unchecked((uint)(short)ReadAbility(input, last)));
                case 857:
                    var index = command.RequireArgument(command.Arguments.Count - 2);
                    if (input.Replay == 1) return Done(input.DatePresent ? Date(input).GetCachedFeeling(index) : 0u);
                    var level = FeelingLevel(input, last);
                    if (input.DatePresent) Date(input).StoreFeeling(index, level);
                    return Done(level);
            }
            //All remaining members are arity-returning scalar writers. The
            //original Process+298 gate suppresses every nonzero replay byte.
            if (input.Replay != 0) return Done(argc);
            switch (native)
            {
                case 84:
                    if (IsRetainedLover(input, last)) input.Lover.AddNativeFriendshipDelta(
                        unchecked((int)command.RequireArgument(command.Arguments.Count - 2)));
                    break;
                case 87:
                case 89:
                    if (!input.RelationshipPresent || last >= 3) break;
                    var value = command.RequireArgument(command.Arguments.Count - 2);
                    var delta = native == 87 ? LovePlusFriendModeNativeRules.GirlFeelingParameterDelta(value) : unchecked((short)value);
                    if (input.DatePresent)
                        (input.DateFeelingDelta ?? throw Unknown("Date feeling writer"))(last, unchecked((uint)delta));
                    else if (UsesLover(input, last)) input.Lover.AddNativeFeelingDelta(delta);
                    else Friend(input, last).AddFeeling(delta);
                    break;
                case 94:
                case 95:
                    if (!input.RelationshipPresent || last >= 3) break;
                    var axisDelta = unchecked((short)command.RequireArgument(command.Arguments.Count - 2));
                    if (UsesLover(input, last))
                    {
                        if (native == 94) input.Lover.AddLegacyPersonalityFirst(axisDelta);
                        else input.Lover.AddLegacyPersonalitySecond(axisDelta);
                    }
                    else
                    {
                        var axes = Friend(input, last).NativePersonality ?? throw Unknown("Friend personality axes");
                        if (native == 94) axes.AddFirst(axisDelta); else axes.AddSecond(axisDelta);
                    }
                    break;
                case 97:
                    if (!input.PlayerPresent) break;
                    var abilityState = Player(input);
                    ReadAbility(input, last); //Unknown old data is not a new zero record.
                    LovePlusOriginalAbilityEffectResolver.ApplyNativeEffect(abilityState, last,
                        unchecked((short)command.RequireArgument(command.Arguments.Count - 2)));
                    break;
                case 100:
                case 101:
                    if (!input.PlayerPresent || unchecked((byte)last) >= LovePlusFriendModeNativeContract.PlayerAxisSelectorDeltas.Length) break;
                    (input.PlayerAxes ?? throw Unknown("Player personality axes")).ApplyScriptSelector(native == 100, last);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(command), "Not a relationship parameter command.");
            }
            return Done(argc);
        }

        private static bool NeedsProcess(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            switch (command.Operation.function_id)
            {
                case 90: return true;
                case 84: case 87: case 89: case 94: case 95: case 97: case 857:
                    return command.Arguments.Count >= 2;
                default: return command.Arguments.Count > 0;
            }
        }

        private static ScenarioCommandResult MissingProcess(NativeCommandContext command)
        {
            switch (command.Operation.function_id)
            {
                case 86: return Done(1);
                case 90: return Done(uint.MaxValue);
                case 84: case 87: case 89: case 91: case 94: case 95: case 97: case 100: case 101:
                    return Done((uint)command.Arguments.Count);
                default: return Done(0);
            }
        }

        private static bool IsRetainedLover(Inputs input, uint girl) => input.RelationshipPresent && girl < 3 &&
            input.Lover != null && input.Lover.NativeMode is 2 or 3 && input.Lover.GirlId == girl;
        private static bool UsesLover(Inputs input, uint girl) => input.RelationshipPresent &&
            input.Lover?.NativeMode == 2 && input.Lover.GirlId == girl;
        private static bool HasRecord(Inputs input, uint girl) => input.RelationshipPresent && girl < 3;
        private static LovePlusRelationshipState Friend(Inputs input, uint girl) => input.Friends?.Invoke(girl) ??
            throw Unknown("Friend relationship record");
        internal static uint CharacterType(Inputs input, uint girl)
        {
            if (!HasRecord(input, girl)) return 0;
            return unchecked((uint)(UsesLover(input, girl)
                ? input.Lover.CharacterType ?? throw Unknown("Lover personality") : Friend(input, girl).CharacterType));
        }
        private static uint RawFeeling(Inputs input, uint girl)
        {
            if (!HasRecord(input, girl)) return 0;
            return unchecked((uint)(short)(UsesLover(input, girl)
                ? input.Lover.Feeling ?? throw Unknown("Lover feeling") : Friend(input, girl).Feeling));
        }
        internal static uint FeelingLevel(Inputs input, uint girl) => !HasRecord(input, girl) ? 0u :
            (uint)LovePlusGirlFeelingRules.Level(unchecked((int)CharacterType(input, girl)), unchecked((short)RawFeeling(input, girl)));
        private static ScenarioGameState Player(Inputs input) => input.PlayerState ?? throw Unknown("Player abilities");
        private static uint ReadAbility(Inputs input, uint selector)
        {
            if (!Player(input).TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(selector < 4 ? selector : 0), out var value))
                throw Unknown("Player ability scalar");
            return value;
        }
        private static LovePlusLoverDateScriptState Date(Inputs input) => input.DateScript ?? throw Unknown("Date feeling cache");
        private static NotSupportedException Unknown(string field) =>
            new NotSupportedException("The actual " + field + " owner is unavailable.");
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);

        //94/95 modify two bounded scalars and their previous values. Publishing
        //a parameter transaction must not also change pending/kind/bounds.
        internal static LovePlusNativePersonalityState CopyParameterAxes(LovePlusNativePersonalityState target,
            LovePlusNativePersonalityState source)
        {
            if (target == null || source == null)
            {
                if (target != null || source != null) throw Unknown("personality axes");
                return null;
            }
            if (target.girl != source.girl || target.kind != source.kind || target.pending != source.pending ||
                target.change != source.change || target.first_lower != source.first_lower || target.first_upper != source.first_upper ||
                target.second_lower != source.second_lower || target.second_upper != source.second_upper)
                throw new InvalidOperationException("Parameter transaction changed unrelated personality state.");
            var result = target.Copy();
            result.first = source.first; result.previous_first = source.previous_first;
            result.second = source.second; result.previous_second = source.previous_second;
            return result;
        }
    }
}
