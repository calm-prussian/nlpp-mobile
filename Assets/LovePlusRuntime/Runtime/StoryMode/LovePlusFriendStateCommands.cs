using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail Friend scores, personality transitions and encounter history.
    /// Inputs describe the actual Process owners; an unobserved owner is not absence.</summary>
    public static class LovePlusFriendStateCommands
    {
        [Flags]
        public enum Changes
        {
            None = 0, Affection = 1, Encounter = 2,
            Points0 = 4, Points1 = 8, Points2 = 16, Points3 = 32,
            Personality = 64, Phase = 128
        }

        public sealed class Inputs
        {
            public bool? ProcessPresent;
            public byte? Replay;
            public bool? RelationshipPresent;
            //Relationship root mode, independently of the Lover record's native mode.
            public int? RelationshipMode;
            public uint? ActiveLoverGirl;
            public Func<uint, LovePlusRelationshipState> Friends;
            public bool? FlagOwnerPresent;
            public ScenarioGameState Flags;
            public bool? PlayerPresent;
            //Player+38 -> Type+24 UINT. This is not the separate Name/self-reference byte.
            public Func<int?> ReadPlayerType;
            public ScenarioGameState History;
            public Action Validate;
            public Action<uint, Changes> RecordWrite;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState Game;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly uint[] ids = { 293, 294, 295, 296, 297, 298, 299, 300, 302, 303, 600 };
        public static IReadOnlyList<uint> Ids => ids;

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            if (bindings.TryGetValue(runtime, out var previous)) previous.Retired = true;
            bindings.Remove(runtime);
            var binding = new Binding { Input = Copy(input), Game = runtime.GameState,
                Process = Process(runtime), Stage = runtime.LoverDateStageContext };
            var validate = input.Validate;
            binding.Input.Validate = () => { ValidateBinding(runtime, binding); validate?.Invoke(); };
            bindings.Add(runtime, binding);
        }

        private static Inputs Copy(Inputs input) => new()
        {
            ProcessPresent = input.ProcessPresent, Replay = input.Replay,
            RelationshipPresent = input.RelationshipPresent, RelationshipMode = input.RelationshipMode,
            ActiveLoverGirl = input.ActiveLoverGirl, Friends = input.Friends,
            FlagOwnerPresent = input.FlagOwnerPresent, Flags = input.Flags,
            PlayerPresent = input.PlayerPresent, ReadPlayerType = input.ReadPlayerType,
            History = input.History, Validate = input.Validate, RecordWrite = input.RecordWrite
        };

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        public static bool TryExecuteBound(NativeCommandContext command, out ScenarioCommandResult result)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!bindings.TryGetValue(command.Runtime, out _)) { result = default; return false; }
            //Do not validate before Execute's original arity/positive32 early return.
            result = Execute(command);
            return true;
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            ValidateBinding(runtime, binding);
            input = Copy(binding.Input);
            return true;
        }

        internal static ScenarioCommandResult ReadAppliedPlayerType(NativeCommandContext command)
        {
            if (!TryGetBoundInputs(command.Runtime, out var input) || input.ProcessPresent != true || input.PlayerPresent != true)
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            input.Validate?.Invoke();
            var kind = input.ReadPlayerType?.Invoke() ??
                throw new NotSupportedException("The actual Player type is unavailable.");
            return ScenarioCommandResult.Completed(unchecked((uint)kind));
        }

        private static void ValidateBinding(ScenarioRuntime runtime, Binding binding)
        {
            if (binding.Retired || !ReferenceEquals(binding.Game, runtime.GameState) ||
                !ReferenceEquals(binding.Process, Process(runtime)) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Friend state commands belong to a retired or replaced Process.");
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, Inputs input)
        {
            if (commands == null || input == null) throw new ArgumentNullException();
            var captured = Copy(input);
            foreach (var id in ids) commands.Register(id, c => Execute(c, captured), replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (EarlyResult(c, out var result)) return result;
            if (TryGetBoundInputs(c.Runtime, out var input)) return Execute(c, input);
            var process = Process(c.Runtime);
            return Execute(c, new Inputs
            {
                ProcessPresent = process != null ? true :
                    c.Runtime.ScriptInputClock.HasValue || c.Runtime.ScriptClockHour.HasValue ? null : (bool?)false,
                Replay = process?.Replay
            });
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, Inputs input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (EarlyResult(c, out var result)) return result;
            if (input == null) throw new ArgumentNullException(nameof(input));
            input.Validate?.Invoke();
            var id = checked((uint)c.Operation.function_id);
            var argc = (uint)c.Arguments.Count;
            var fallback = DefaultResult(id, argc);
            if (!(input.ProcessPresent ?? throw Missing("Process presence"))) return Done(fallback);
            if (id != 293 && id != 294 && id != 299 &&
                (input.Replay ?? throw Missing("Process replay byte")) != 0) return Done(argc);

            if (id == 302)
            {
                if (!(input.PlayerPresent ?? throw Missing("Player presence"))) return Done(argc);
                var historyGirl = c.RequireLastArgument();
                if (historyGirl >= 3) return Done(argc);
                (input.History ?? throw Missing("actual Player encounter-history owner")).PushEncounterLog(historyGirl);
                return Done(argc);
            }

            if (id == 298) return Encounter(c, input);
            var girl = id == 296 ? c.RequireArgument(c.Arguments.Count - 2) : c.RequireLastArgument();
            if (id == 296)
            {
                if (girl >= 3) return Done(argc);
                if (!(input.RelationshipPresent ?? throw Missing("Relationship presence"))) return Done(argc);
                if (!(input.PlayerPresent ?? throw Missing("Player presence"))) return Done(argc);
                var choice = c.RequireLastArgument();
                if (choice < 1 || choice > 3) return Done(argc);
            }
            if (id == 303 || id == 600)
            {
                if (!(input.RelationshipPresent ?? throw Missing("Relationship presence"))) return Done(argc);
                //These wrappers test the pointer, but do not read the bank itself.
                if (!(input.FlagOwnerPresent ?? throw Missing("Bit owner presence"))) return Done(argc);
            }
            var relationship = Friend(input, girl);
            if (relationship == null) return Done(fallback);

            switch (id)
            {
                case 293:
                    return Done(FlagState(input) is ScenarioGameState routeFlags
                        ? (uint)LovePlusFriendModeNativeRules.ResolveQuestResultRoute(girl, routeFlags) : 0u);
                case 294:
                    return Done(unchecked((uint)(short)relationship.Tokimeki));
                case 299:
                    return Done((uint)LovePlusFriendModeNativeRules.ResolveWantedCharacterType(girl, relationship.CharacterTypePoints));
                case 295:
                    AddAffection(input, relationship, unchecked((short)c.RequireArgument(c.Arguments.Count - 2)));
                    break;
                case 296:
                {
                    var choice = c.RequireLastArgument();
                    var playerType = (input.ReadPlayerType ?? throw Missing("Player Type owner"))()
                        ?? throw Missing("Player Type word");
                    var delta = LovePlusFriendModeNativeRules.ChoiceDelta(girl, playerType == 1 || playerType == 3 ? 1 : 0, choice);
                    AddAffection(input, relationship, delta);
                    break;
                }
                case 297:
                {
                    var type = c.RequireArgument(c.Arguments.Count - 2);
                    if (type >= 4 || !LovePlusFriendModeNativeRules.IsCharacterTypeAllowed(girl, (int)type)) return Done(argc);
                    var flags = FlagState(input);
                    var delta = flags == null ? 1 : LovePlusFriendModeNativeRules.CharacterTypePointDelta(girl, flags);
                    relationship.AddCharacterTypePoint((int)type, delta);
                    input.RecordWrite?.Invoke(girl, (Changes)((int)Changes.Points0 << (int)type));
                    break;
                }
                case 300:
                {
                    var requested = c.RequireArgument(c.Arguments.Count - 2);
                    var type = requested < 4 && LovePlusFriendModeNativeRules.IsCharacterTypeAllowed(girl, (int)requested)
                        ? (int)requested : LovePlusFriendModeNativeRules.NaturalCharacterType(girl);
                    var personality = relationship.NativePersonality ?? throw Missing("Friend personality axes and metadata");
                    var phase = relationship.CharacterTypeChangeState;
                    personality.SetAxesForType(type);
                    personality.ConfirmPending();
                    relationship.SynchronizeNativeCharacterType();
                    var changes = Changes.Personality;
                    if (phase <= 5)
                    {
                        var natural = type == LovePlusFriendModeNativeRules.NaturalCharacterType(girl);
                        relationship.SetCharacterTypeChangeState(phase <= 1 ? natural ? 2 : 4 : phase <= 3 ? natural ? 7 : 4 : 7);
                        changes |= Changes.Phase;
                    }
                    input.RecordWrite?.Invoke(girl, changes);
                    break;
                }
                case 303:
                case 600:
                {
                    var phase = relationship.CharacterTypeChangeState;
                    if (id == 303)
                    {
                        if (phase != 0) return Done(argc);
                        var wanted = LovePlusFriendModeNativeRules.ResolveWantedCharacterType(girl, relationship.CharacterTypePoints);
                        relationship.SetCharacterTypeChangeState(LovePlusFriendModeNativeRules.StartCharacterTypeChange(girl, phase, wanted));
                    }
                    else
                    {
                        if (phase != 2 && phase != 4 && phase != 6) return Done(argc);
                        relationship.SetCharacterTypeChangeState(LovePlusFriendModeNativeRules.StepCharacterTypeChange(phase));
                    }
                    input.RecordWrite?.Invoke(girl, Changes.Phase);
                    break;
                }
                default: throw new ArgumentOutOfRangeException(nameof(c));
            }
            return Done(argc);
        }

        private static ScenarioCommandResult Encounter(NativeCommandContext c, Inputs input)
        {
            var argc = (uint)c.Arguments.Count;
            if (!(input.RelationshipPresent ?? throw Missing("Relationship presence"))) return Done(argc);
            var mode = Mode(input);
            var girl = c.RequireLastArgument();
            var target = Friend(input, girl);
            LovePlusRelationshipState[] records = null;
            if (mode == 1 || mode == 3)
            {
                records = new LovePlusRelationshipState[3];
                for (var g = 0u; g < 3; g++) records[g] = ReadFriend(input, g);
            }
            var count = target == null ? 0 : records == null ? target.EncounterCount : Math.Min(255, target.EncounterCount + 1);
            //268528's table shares the zero/one entry, both add2.
            var delta = LovePlusFriendModeNativeRules.EncounterAffectionDelta(count);
            var cap = target == null ? 0 : AffectionCap(input, girl);
            //Preflight every required observation before mutating a transaction.
            if (records != null)
                for (var g = 0u; g < 3; g++)
                {
                    if (records[g] == null) continue;
                    records[g].SetEncounterCount(g == girl ? Math.Min(255, records[g].EncounterCount + 1) : 0);
                    input.RecordWrite?.Invoke(g, Changes.Encounter);
                }
            if (target != null) ApplyAffection(input, target, delta, cap);
            return Done(argc);
        }

        private static void AddAffection(Inputs input, LovePlusRelationshipState relationship, int delta) =>
            ApplyAffection(input, relationship, delta, AffectionCap(input, relationship.GirlSelector));

        private static void ApplyAffection(Inputs input, LovePlusRelationshipState relationship, int delta, int cap)
        {
            var sum = unchecked((short)(relationship.Tokimeki + unchecked((short)delta)));
            var bounded = Math.Max(0, Math.Min(255, (int)sum));
            //2683c4 writes twice even at the cap, preserving the scalar's previous value.
            relationship.SetTokimeki(bounded);
            relationship.SetTokimeki(Math.Min(bounded, cap));
            input.RecordWrite?.Invoke(relationship.GirlSelector, Changes.Affection);
        }

        private static int AffectionCap(Inputs input, uint girl)
        {
            var flags = FlagState(input);
            return flags == null ? 0 : LovePlusFriendModeNativeRules.AffectionCap(girl, flags);
        }

        private static ScenarioGameState FlagState(Inputs input)
        {
            if (!(input.FlagOwnerPresent ?? throw Missing("Bit owner presence"))) return null;
            return input.Flags ?? throw Missing("actual Bit bank");
        }

        private static LovePlusRelationshipState Friend(Inputs input, uint girl)
        {
            if (girl >= 3) return null;
            if (!(input.RelationshipPresent ?? throw Missing("Relationship presence"))) return null;
            if (Mode(input) == 2 && (input.ActiveLoverGirl ?? throw Missing("current Lover girl")) == girl) return null;
            return ReadFriend(input, girl);
        }

        private static LovePlusRelationshipState ReadFriend(Inputs input, uint girl)
        {
            var value = (input.Friends ?? throw Missing("actual Friend records"))(girl);
            if (value != null && value.GirlSelector != girl) throw new InvalidOperationException("Friend record identity changed.");
            return value;
        }

        private static int Mode(Inputs input)
        {
            var value = input.RelationshipMode ?? throw Missing("Relationship mode");
            if (value < 0 || value > 3) throw Missing("supported Relationship mode");
            return value;
        }

        private static bool EarlyResult(NativeCommandContext c, out ScenarioCommandResult result)
        {
            var id = c.Operation.function_id;
            if (id < 0 || id > uint.MaxValue || Array.IndexOf(ids, (uint)id) < 0) throw new ArgumentOutOfRangeException(nameof(c));
            var argc = (uint)c.Arguments.Count;
            var minimum = id == 295 || id == 296 || id == 297 || id == 300 ? 2u : 1u;
            if (argc < minimum || id == 295 && unchecked((int)c.RequireArgument(c.Arguments.Count - 2)) <= 0)
            { result = Done(DefaultResult((uint)id, argc)); return true; }
            result = default;
            return false;
        }

        private static uint DefaultResult(uint id, uint argc) => id == 293 ? 3u : id == 294 ? 0u : id == 299 ? 4u : argc;
        private static LovePlusLoverScriptProcessState Process(ScenarioRuntime runtime) => runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);
        private static NotSupportedException Missing(string owner) => new("Friend state command requires observed " + owner + ".");
    }
}
